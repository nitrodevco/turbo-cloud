using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Orleans;
using Turbo.Primitives.Messages.Outgoing.Handshake;
using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Texts;

namespace Turbo.Gamedata.ClientReleases;

/// <summary>
/// Has everyone online load the client again: a warning first, then every connection closed with
/// <see cref="DisconnectReasonEventMessageComposer.IncompatibleClientVersion"/>, on which a client
/// reloads.
/// </summary>
internal sealed class ClientReload(
    ISessionGateway sessionGateway,
    IGrainFactory grainFactory,
    IHotelTextProvider textProvider,
    ILogger<ClientReload> logger
)
{
    /// <summary>The hotel text everyone online is warned with; <c>{seconds}</c> is the wait.</summary>
    public const string NOTICE_TEXT = "hotel.client_update.notice";

    private const string DEFAULT_NOTICE =
        "The hotel has been updated. Your client will reload in {seconds} seconds.";
    private const string CLOSE_REASON = "the hotel's packet ids changed";

    public async Task WarnAsync(TimeSpan wait, CancellationToken ct)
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
    /// Every connection, signed in or not: each was made by a client with the old ids. The
    /// reason's header is one of the two no shuffle moves, so that client still reads it.
    /// </summary>
    public Task CloseEveryoneAsync() =>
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
