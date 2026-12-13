using System;
using System.IO;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Turbo.Web.Configuration;
using Turbo.WebApi.Docs;

namespace Turbo.Web.Api;

/// <summary>
/// The public API's own description (<c>/api/public/api-docs</c>, where Habbo serves its): the
/// OpenAPI document the server's build wrote from the routes (<see cref="ApiDocument"/>), sent as
/// the file it is. Nothing is worked out when it is asked for; a server without the file answers
/// 404.
/// </summary>
internal sealed class PublicApiDocsEndpoints(IOptions<WebConfig> config)
{
    private const string TAG = "Lists";
    private const string CACHE = "public, max-age=300";

    private PublicApiConfig Api => config.Value.PublicApi;

    public void Map(IEndpointRouteBuilder api)
    {
        if (!Api.Enabled)
            return;

        api.MapGet("/public/api-docs", Docs)
            .WithApiDoc(new ApiDoc(TAG, "This document: the public API as OpenAPI 3.1."));
    }

    private IResult Docs(HttpContext http)
    {
        ApiCors.AllowOrigin(http, Api.AllowedOrigins);

        var file = Path.GetFullPath(Api.DocsFile, AppContext.BaseDirectory);

        if (!File.Exists(file))
            return PublicApiResults.NotFound();

        http.Response.Headers.CacheControl = CACHE;

        return Results.File(
            file,
            "application/json; charset=utf-8",
            lastModified: File.GetLastWriteTimeUtc(file)
        );
    }
}
