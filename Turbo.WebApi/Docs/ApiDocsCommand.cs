using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;

namespace Turbo.WebApi.Docs;

/// <summary>
/// <c>Turbo.Main api-docs</c>: writes the hotel's API document from the documented route sets
/// the host registered, mapped as the web host maps them but never listened on, and built over
/// stand-ins (<see cref="DescribeOnlyServices"/>) rather than the hotel: it needs no database
/// and starts nothing. Beside the document it writes the page a person reads
/// (<see cref="ApiDocumentPage"/>). The server's build runs it, so the files beside the server
/// always describe that build's routes.
/// </summary>
public static class ApiDocsCommand
{
    private const string TITLE = "Turbo public API";

    /// <summary>
    /// Writes the document to <paramref name="outPath"/> and its page beside it
    /// (<see cref="ApiDocumentPage.FileOf"/>), replacing what is there only when it differs.
    /// </summary>
    public static async Task WriteAsync(
        IServiceCollection registered,
        string version,
        string outPath,
        CancellationToken ct
    )
    {
        var services = new DescribeOnlyServices();
        IWebApiRoutes[] routes =
        [
            .. registered
                .Where(x =>
                    x.ServiceType == typeof(IWebApiRoutes) && x.ImplementationType is not null
                )
                .Select(x =>
                    (IWebApiRoutes)
                        ActivatorUtilities.CreateInstance(services, x.ImplementationType!)
                ),
        ];
        var endpoints = await WebApiRouteTable.OfDocumentedAsync(routes).ConfigureAwait(false);
        var document = ApiDocument.Build(endpoints, TITLE, version);
        var file = Path.GetFullPath(outPath);

        await WriteChangedAsync(file, JsonSerializer.Serialize(document, ApiDocument.FILE_JSON), ct)
            .ConfigureAwait(false);
        await WriteChangedAsync(ApiDocumentPage.FileOf(file), ApiDocumentPage.Render(document), ct)
            .ConfigureAwait(false);
    }

    /// <summary>Left alone when nothing changed, so a build that changed no route rewrites no file.</summary>
    private static async Task WriteChangedAsync(string file, string text, CancellationToken ct)
    {
        if (
            File.Exists(file)
            && string.Equals(
                await File.ReadAllTextAsync(file, ct).ConfigureAwait(false),
                text,
                StringComparison.Ordinal
            )
        )
            return;

        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, text, ct).ConfigureAwait(false);
    }
}
