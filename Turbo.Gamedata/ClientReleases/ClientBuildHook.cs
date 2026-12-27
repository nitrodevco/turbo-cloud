using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Gamedata.Configuration;

namespace Turbo.Gamedata.ClientReleases;

/// <summary>
/// The hotel's build hook (<see cref="ClientUpdateConfig.DeployUrl"/>): a client hosted somewhere
/// else, built there with the waiting ids when its address is called.
/// </summary>
internal sealed class ClientBuildHook(
    IOptionsMonitor<ClientUpdateConfig> config,
    IHttpClientFactory http,
    ILogger<ClientBuildHook> logger
)
{
    public const string HTTP_CLIENT = "client-build-hook";

    public bool Configured => Address(config.CurrentValue) is not null;

    /// <summary>Calls it; throws <see cref="InvalidOperationException"/> when it does not accept.</summary>
    public async Task CallAsync(CancellationToken ct)
    {
        var settings = config.CurrentValue;
        var address = Address(settings)
            ?? throw new InvalidOperationException("The hotel has no build hook any more.");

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

            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException(
                    $"The build hook refused: it answered {(int)response.StatusCode}."
                );
        }
        catch (Exception ex)
            when (ex is HttpRequestException or FormatException
                || (ex is OperationCanceledException && !ct.IsCancellationRequested)
            )
        {
            // The address is a secret, which the exception may hold.
            logger.LogWarning("The build hook could not be called: {Error}", ex.GetType().Name);

            throw new InvalidOperationException("The build hook could not be reached.");
        }
    }

    private static Uri? Address(ClientUpdateConfig settings) =>
        Uri.TryCreate(settings.DeployUrl.Trim(), UriKind.Absolute, out var address)
        && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp)
            ? address
            : null;
}
