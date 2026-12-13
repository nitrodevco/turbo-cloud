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
/// and starts nothing. The server's build runs it, so the file beside the server always
/// describes that build's routes.
/// </summary>
public static class ApiDocsCommand
{
    private const string TITLE = "Turbo public API";

    /// <summary>Writes the document to <paramref name="outPath"/>, replacing what is there only when it differs.</summary>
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
        var json = JsonSerializer.Serialize(
            ApiDocument.Build(endpoints, TITLE, version),
            ApiDocument.FILE_JSON
        );
        var file = Path.GetFullPath(outPath);

        // Left alone when nothing changed, so a build that changed no route rewrites no file.
        if (
            File.Exists(file)
            && string.Equals(
                await File.ReadAllTextAsync(file, ct).ConfigureAwait(false),
                json,
                StringComparison.Ordinal
            )
        )
            return;

        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, json, ct).ConfigureAwait(false);
    }
}
