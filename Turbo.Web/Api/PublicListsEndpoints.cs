using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Turbo.Players.Configuration;
using Turbo.Web.Configuration;
using Turbo.WebApi.Docs;

namespace Turbo.Web.Api;

/// <summary>
/// The public API's ping and hot looks (Habbo's OpenAPI document). <c>/public/ping</c> answers an
/// empty 200 while the API is up. <c>/public/lists/hotlooks</c> is the hotel's hot looks, the
/// avatar editor's own (<see cref="PlayerConfig.HotLooks"/>), as the XML Habbo answers
/// (2026-12-13): <c>&lt;habbos url="/habbo-imaging/avatar/"&gt;&lt;habbo gender="m" figure="..."
/// hash="..."/&gt;&lt;/habbos&gt;</c>.
/// </summary>
internal sealed class PublicListsEndpoints(
    IOptions<PlayerConfig> players,
    IOptions<WebConfig> config
)
{
    private const string TAG = "Lists";

    private PublicApiConfig Api => config.Value.PublicApi;

    public void Map(IEndpointRouteBuilder api)
    {
        if (!Api.Enabled)
            return;

        api.MapGet("/public/ping", Ping)
            .WithApiDoc(new ApiDoc(TAG, "Whether the public API answers: an empty 200."));
        api.MapGet("/public/lists/hotlooks", HotLooks)
            .WithApiDoc(
                new ApiDoc(TAG, "The hotel's hot looks, as XML.")
                {
                    ResponseContentType = "text/xml",
                }
            );
    }

    private IResult Ping(HttpContext http)
    {
        ApiCors.AllowOrigin(http, Api.AllowedOrigins);

        return Results.Ok();
    }

    private IResult HotLooks(HttpContext http)
    {
        ApiCors.AllowOrigin(http, Api.AllowedOrigins);

        var looks = new XElement(
            "habbos",
            new XAttribute("url", Api.HotLooksImagingUrl),
            players
                .Value.HotLooks.Where(look => !string.IsNullOrWhiteSpace(look.Figure))
                .Select(look => new XElement(
                    "habbo",
                    new XAttribute("gender", look.Gender),
                    new XAttribute("figure", look.Figure),
                    new XAttribute("hash", HashOf(look.Figure))
                ))
        );

        return Results.Text(
            looks.ToString(SaveOptions.DisableFormatting),
            "text/xml; charset=utf-8"
        );
    }

    /// <summary>
    /// 32 hex digits that name a figure, as Habbo's <c>hash</c> does. Habbo's is not a plain MD5
    /// of the figure (checked against its list) and how it is made is not documented, so this is
    /// the hotel's own: the first half of the figure's SHA-256 (inference).
    /// </summary>
    private static string HashOf(string figure) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(figure)), 0, 16);
}
