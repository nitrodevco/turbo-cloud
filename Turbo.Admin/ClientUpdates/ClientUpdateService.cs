using System;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Admin.Configuration;
using Turbo.Primitives.Messages.Outgoing.Handshake;
using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Texts;

namespace Turbo.Admin.ClientUpdates;

/// <summary>
/// Changing the hotel's packet ids without cutting anyone off unannounced
/// (<c>docs/packet-ids.md</c>). Rotating stores new ids as pending; a client build reads them,
/// and when it says it has finished (or staff say so) everyone online is warned, and after
/// <see cref="ClientUpdateConfig.ReloadNoticeSeconds"/> the server speaks the new ids and closes
/// every connection with <see cref="DisconnectReasonEventMessageComposer.IncompatibleClientVersion"/>,
/// which a client answers by loading the new build. The countdown is process state: a restart
/// leaves the ids pending.
/// </summary>
internal sealed class ClientUpdateService(
    IPacketProtocol protocol,
    IOptionsMonitor<ClientUpdateConfig> config,
    IHttpClientFactory http,
    ISessionGateway sessionGateway,
    IGrainFactory grainFactory,
    IHotelTextProvider textProvider,
    TimeProvider timeProvider,
    ILogger<ClientUpdateService> logger
)
{
    public const string HTTP_CLIENT = "turbo-admin-client-deploy";

    /// <summary>The hotel text everyone online is warned with; <c>{seconds}</c> is the wait.</summary>
    public const string NOTICE_TEXT = "hotel.client_update.notice";

    private const string DEFAULT_NOTICE =
        "The hotel has been updated. Your client will reload in {seconds} seconds.";
    private const string CLOSE_REASON = "the hotel's packet ids changed";

    private readonly Lock _gate = new();
    private CancellationTokenSource? _countdown;
    private DateTime? _activatesAtUtc;

    public async Task<ClientUpdateStatus> StatusAsync(CancellationToken ct)
    {
        var pending = await protocol.ReadPendingAsync(ct).ConfigureAwait(false);
        var settings = config.CurrentValue;
        DateTime? activatesAtUtc;

        lock (_gate)
            activatesAtUtc = _activatesAtUtc;

        return new ClientUpdateStatus(
            protocol.Revision,
            pending?.Revision,
            pending is null ? null : activatesAtUtc,
            DeployAddress(settings) is not null,
            settings.BuildToken.Length > 0
        );
    }

    /// <summary>Whether <paramref name="presented"/> is the hotel's build token; never when it has none.</summary>
    public bool IsBuildToken(string? presented)
    {
        var expected = config.CurrentValue.BuildToken;

        return expected.Length > 0
            && presented is not null
            && CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(presented),
                Encoding.UTF8.GetBytes(expected)
            );
    }

    /// <summary>The ids the next client is built with: the pending ones, else the ones spoken now.</summary>
    public async Task<PacketManifest> ManifestToBuildAsync(CancellationToken ct) =>
        await protocol.ReadPendingAsync(ct).ConfigureAwait(false) ?? protocol.Manifest;

    /// <summary>New pending ids, unless the countdown to the ones already pending runs.</summary>
    public async Task<ClientUpdateResult> RotateAsync(CancellationToken ct)
    {
        lock (_gate)
        {
            if (_countdown is not null)
                return ClientUpdateResult.CountingDown;
        }

        await protocol.RotateAsync(ct).ConfigureAwait(false);

        return ClientUpdateResult.Done;
    }

    /// <summary>Forgets the pending ids, calling off a countdown to them.</summary>
    public async Task<ClientUpdateResult> DiscardAsync(CancellationToken ct)
    {
        CancellationTokenSource? countdown;

        lock (_gate)
        {
            countdown = _countdown;
            _countdown = null;
            _activatesAtUtc = null;
        }

        if (countdown is not null)
            await countdown.CancelAsync().ConfigureAwait(false);

        return await protocol.DiscardPendingAsync(ct).ConfigureAwait(false)
            ? ClientUpdateResult.Done
            : ClientUpdateResult.NothingPending;
    }

    /// <summary>
    /// Warns everyone online and starts the countdown to the pending ids.
    /// <paramref name="builtRevision"/> is what a finished build says it was made with; null when
    /// staff vouch for the build themselves.
    /// </summary>
    public async Task<ClientUpdateResult> BeginActivationAsync(
        string? builtRevision,
        CancellationToken ct
    )
    {
        var pending = await protocol.ReadPendingAsync(ct).ConfigureAwait(false);

        if (pending is null)
            return ClientUpdateResult.NothingPending;

        if (
            builtRevision is not null
            && !string.Equals(builtRevision, pending.Revision, StringComparison.Ordinal)
        )
            return ClientUpdateResult.RevisionMismatch;

        var wait = TimeSpan.FromSeconds(Math.Max(0, config.CurrentValue.ReloadNoticeSeconds));
        CancellationTokenSource countdown;

        lock (_gate)
        {
            if (_countdown is not null)
                return ClientUpdateResult.CountingDown;

            countdown = _countdown = new CancellationTokenSource();
            _activatesAtUtc = timeProvider.GetUtcNow().UtcDateTime + wait;
        }

        ActivateAfterAsync(pending.Revision, wait, countdown)
            .LogAndForget(logger, "bring the pending packet ids into use");

        return ClientUpdateResult.Done;
    }

    /// <summary>Calls the hotel's deploy address, so the client is built with the manifest again.</summary>
    public async Task<ClientDeployResult> DeployAsync(CancellationToken ct)
    {
        var settings = config.CurrentValue;

        if (DeployAddress(settings) is not { } address)
            return ClientDeployResult.NotConfigured;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, settings.DeployTimeoutSeconds)));

        try
        {
            using var request = new HttpRequestMessage(
                new HttpMethod(settings.DeployMethod.Trim().ToUpperInvariant()),
                address
            );
            using var response = await http.CreateClient(HTTP_CLIENT)
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .ConfigureAwait(false);

            if (response.IsSuccessStatusCode)
                return ClientDeployResult.Sent;

            // The address is a secret: only its answer is logged.
            logger.LogWarning(
                "The client's deploy address answered {Status}",
                (int)response.StatusCode
            );

            return ClientDeployResult.Refused;
        }
        catch (Exception ex)
            when (ex is HttpRequestException or FormatException
                || (ex is OperationCanceledException && !ct.IsCancellationRequested)
            )
        {
            logger.LogWarning(
                "The client's deploy address could not be called: {Error}",
                ex.GetType().Name
            );

            return ClientDeployResult.Failed;
        }
    }

    private static Uri? DeployAddress(ClientUpdateConfig settings) =>
        Uri.TryCreate(settings.DeployUrl.Trim(), UriKind.Absolute, out var address)
        && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp)
            ? address
            : null;

    private async Task ActivateAfterAsync(
        string revision,
        TimeSpan wait,
        CancellationTokenSource countdown
    )
    {
        var ct = countdown.Token;

        try
        {
            if (wait > TimeSpan.Zero)
            {
                await WarnAsync(wait, ct).ConfigureAwait(false);
                await Task.Delay(wait, timeProvider, ct).ConfigureAwait(false);
            }

            // Rotated again or discarded while the warning ran would have cancelled this; a
            // pending manifest that is no longer the one warned about is left alone all the same.
            var pending = await protocol.ReadPendingAsync(ct).ConfigureAwait(false);

            if (pending?.Revision != revision)
                return;

            if (!await protocol.ActivatePendingAsync(ct).ConfigureAwait(false))
                return;

            logger.LogWarning(
                "The server speaks revision {Revision} now; every connection is closed for its client to load the new build",
                protocol.Revision
            );

            await CloseEveryoneAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Called off: the ids stay pending, or were discarded.
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_countdown, countdown))
                {
                    _countdown = null;
                    _activatesAtUtc = null;
                }
            }

            countdown.Dispose();
        }
    }

    private async Task WarnAsync(TimeSpan wait, CancellationToken ct)
    {
        try
        {
            var template = await textProvider.GetTextAsync(NOTICE_TEXT, ct).ConfigureAwait(false)
                ?? DEFAULT_NOTICE;

            await grainFactory
                .SendComposerToPlayersAsync(
                    sessionGateway.GetOnlinePlayerIds(),
                    new HabboBroadcastMessageComposer
                    {
                        Message = template.Replace(
                            "{seconds}",
                            ((int)Math.Ceiling(wait.TotalSeconds)).ToString(
                                CultureInfo.InvariantCulture
                            ),
                            StringComparison.Ordinal
                        ),
                    },
                    ct
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Unwarned players are still disconnected with the reason their client reloads on.
            logger.LogError(ex, "Failed to warn players that the client is about to reload");
        }
    }

    /// <summary>
    /// Every connection, signed in or not: each was made by a client built with the old ids. The
    /// reason's header is one of the two no rotation moves, so that client still reads it.
    /// </summary>
    private Task CloseEveryoneAsync() =>
        Task.WhenAll(sessionGateway.GetSessions().Select(CloseAsync));

    private async Task CloseAsync(ISessionContext session)
    {
        try
        {
            await session
                .SendComposerAsync(
                    new DisconnectReasonEventMessageComposer
                    {
                        Reason = DisconnectReasonEventMessageComposer.IncompatibleClientVersion,
                    },
                    CancellationToken.None
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Failed to tell session {SessionKey} why it is closed",
                session.SessionKey
            );
        }

        try
        {
            await session.CloseSessionAsync(CLOSE_REASON).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to close session {SessionKey}", session.SessionKey);
        }
    }
}
