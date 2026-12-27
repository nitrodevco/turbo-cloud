using System;
using System.Diagnostics.CodeAnalysis;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Turbo.Gamedata.Configuration;

namespace Turbo.Gamedata.ClientReleases;

/// <summary>
/// Loads what was published as a player's browser would, from its public address: a folder the web
/// server does not serve, or a cache that still has the page before, would otherwise only show in
/// players who can't come back.
/// </summary>
internal sealed class ClientPageCheck(
    IOptionsMonitor<ClientUpdateConfig> config,
    IHttpClientFactory http,
    TimeProvider time
)
{
    public const string HTTP_CLIENT = "client-page-check";

    private static readonly TimeSpan BETWEEN = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Asks until the answer holds <paramref name="expected"/> or
    /// <see cref="ClientUpdateConfig.PageCheckSeconds"/> have passed; then throws
    /// <see cref="InvalidOperationException"/> with <paramref name="otherwise"/> and what came instead.
    /// </summary>
    [SuppressMessage(
        "Usage",
        "CA2234:Pass system uri objects instead of strings",
        Justification = "The address is what staff typed; one that is none is answered as any other failure."
    )]
    public async Task ExpectAsync(
        string address,
        string expected,
        string otherwise,
        CancellationToken ct
    )
    {
        var until =
            time.GetUtcNow()
            + TimeSpan.FromSeconds(Math.Max(0, config.CurrentValue.PageCheckSeconds));

        while (true)
        {
            string came;

            try
            {
                using var response = await http.CreateClient(HTTP_CLIENT)
                    .GetAsync(address, ct)
                    .ConfigureAwait(false);
                var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

                if (
                    response.IsSuccessStatusCode
                    && text.Contains(expected, StringComparison.Ordinal)
                )
                    return;

                came = response.IsSuccessStatusCode
                    ? "it answers with something else"
                    : $"it answers {(int)response.StatusCode}";
            }
            catch (Exception ex)
                when (ex is HttpRequestException or InvalidOperationException or UriFormatException
                    || (ex is OperationCanceledException && !ct.IsCancellationRequested)
                )
            {
                came = $"it can't be reached from this server ({ex.Message})";
            }

            if (time.GetUtcNow() + BETWEEN > until)
                throw new InvalidOperationException($"{otherwise} {address}: {came}.");

            await Task.Delay(BETWEEN, time, ct).ConfigureAwait(false);
        }
    }
}
