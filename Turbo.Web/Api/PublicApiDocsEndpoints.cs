using System;
using System.IO;
using System.Linq;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Turbo.Web.Configuration;
using Turbo.WebApi.Docs;

namespace Turbo.Web.Api;

/// <summary>
/// The public API's own description (<c>/api/public/api-docs</c>, where Habbo serves its): the
/// OpenAPI document the server's build wrote from the routes (<see cref="ApiDocument"/>), sent as
/// the file it is, or to a browser the page of it the build wrote beside it
/// (<see cref="ApiDocumentPage"/>). Nothing is worked out when it is asked for; a server without
/// the file answers 404.
/// </summary>
internal sealed class PublicApiDocsEndpoints(IOptions<WebConfig> config)
{
    private const string TAG = "Lists";
    private const string CACHE = "public, max-age=300";
    private const string JSON = "application/json; charset=utf-8";
    private const string HTML = "text/html";

    private PublicApiConfig Api => config.Value.PublicApi;

    public void Map(IEndpointRouteBuilder api)
    {
        if (!Api.Enabled)
            return;

        api.MapGet("/public/api-docs", Docs)
            .WithApiDoc(
                new ApiDoc(TAG, "This document: the public API as OpenAPI 3.1.")
                {
                    Description =
                        "A caller whose Accept header names text/html, as a browser's does, is answered the same routes as a page.",
                }
            );
    }

    private IResult Docs(HttpContext http)
    {
        ApiCors.AllowOrigin(http, Api.AllowedOrigins);

        var file = Path.GetFullPath(Api.DocsFile, AppContext.BaseDirectory);
        var page = ApiDocumentPage.FileOf(file);

        if (!File.Exists(file))
            return PublicApiResults.NotFound();

        // One address, two answers: a cache keeps them apart by what was asked for. A hotel that
        // wrote its own document and no page answers the document to a browser too.
        http.Response.Headers.Append(HeaderNames.Vary, HeaderNames.Accept);
        http.Response.Headers.CacheControl = CACHE;

        return WantsPage(http.Request) && File.Exists(page)
            ? Results.File(
                page,
                $"{HTML}; charset=utf-8",
                lastModified: File.GetLastWriteTimeUtc(page)
            )
            : Results.File(file, JSON, lastModified: File.GetLastWriteTimeUtc(file));
    }

    /// <summary>Whether the caller names a page among what it takes; <c>*/*</c> alone, a tool's, does not.</summary>
    private static bool WantsPage(HttpRequest request) =>
        MediaTypeHeaderValue.TryParseList(request.Headers.Accept, out var accepted)
        && accepted.Any(x => x.MediaType.Equals(HTML, StringComparison.OrdinalIgnoreCase));
}
