using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;

namespace Turbo.Admin.Api;

/// <summary>
/// A large file staff send as JSON, read here rather than bound: it may be larger than the server
/// takes of a request otherwise, and one that does not read is answered with why.
/// </summary>
internal static class AdminJsonBody
{
    /// <summary>
    /// The request's body, or the sentence to answer when there is none to use.
    /// <paramref name="what"/> is what staff call the file ("capture", "room file").
    /// </summary>
    public static async Task<(T? Body, string Problem)> ReadAsync<T>(
        HttpContext http,
        string what,
        long maxBytes,
        JsonSerializerOptions options,
        ILogger logger,
        CancellationToken ct
    )
        where T : class
    {
        var missing = $"Send the {what} as JSON.";

        if (!http.Request.HasJsonContentType())
            return (null, missing);

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            limit.MaxRequestBodySize = maxBytes;

        try
        {
            return (
                await http.Request.ReadFromJsonAsync<T>(options, ct).ConfigureAwait(false),
                missing
            );
        }
        catch (BadHttpRequestException ex)
            when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return (null, $"A {what} is at most {maxBytes / (1024 * 1024)} MB.");
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "A {What} staff sent could not be read as JSON", what);

            return (null, $"That is not a {what}: {ex.Message}");
        }
    }
}
