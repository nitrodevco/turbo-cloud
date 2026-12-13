using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Turbo.Primitives.Catalog.Marketplace;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Web.Api.Contracts;
using Turbo.Web.Configuration;
using Turbo.WebApi.Docs;

namespace Turbo.Web.Api;

/// <summary>
/// The public API's marketplace figures (Habbo's OpenAPI document):
/// <c>POST /public/marketplace/stats/batch</c>, for floor furni (<c>roomItems</c>) and wall furni
/// (<c>wallItems</c>) named by class name. As Habbo's answers (2026-12-13): a name that is no
/// furni is left out, a body with neither list answers two empty ones, and a body that is not
/// JSON or not of that shape is refused in plain words, <c>Bad JSON</c> and <c>Bad request</c>.
/// </summary>
internal sealed class PublicMarketplaceEndpoints(
    IMarketplaceService marketplace,
    IOptions<WebConfig> config
)
{
    private const string TAG = "Marketplace";

    private const string BATCH = "/public/marketplace/stats/batch";

    private PublicApiConfig Api => config.Value.PublicApi;

    public void Map(IEndpointRouteBuilder api)
    {
        if (!Api.Enabled)
            return;

        api.MapPost(BATCH, BatchAsync)
            .WithApiDoc(
                new ApiDoc(TAG, "The marketplace's figures for the furni a call names.")
                {
                    Response = typeof(PublicApiMarketplaceStats),
                    Description =
                        "The body is {\"roomItems\":[{\"item\":\"<furni name>\"}],\"wallItems\":[...]}; "
                        + "either list may be left out. A call that names more furni than the hotel "
                        + "allows in one batch is answered 400.",
                }
            );
        // A browser asks before a JSON POST from another site (a CORS preflight).
        api.MapMethods(BATCH, [HttpMethods.Options], Preflight);
    }

    private IResult Preflight(HttpContext http)
    {
        if (ApiCors.AllowOrigin(http, Api.AllowedOrigins))
        {
            http.Response.Headers.AccessControlAllowMethods = "POST";
            http.Response.Headers.AccessControlAllowHeaders = "Content-Type";
            http.Response.Headers.AccessControlMaxAge = "600";
        }

        return Results.NoContent();
    }

    private async Task<IResult> BatchAsync(HttpContext http, CancellationToken ct)
    {
        ApiCors.AllowOrigin(http, Api.AllowedOrigins);

        if (await ReadBodyAsync(http, ct).ConfigureAwait(false) is not { } body)
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

        JsonNode? json;

        try
        {
            json = JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return Results.Text("Bad JSON", statusCode: StatusCodes.Status400BadRequest);
        }

        if (
            json is not JsonObject batch
            || !TryReadItems(batch["roomItems"], out var roomItems)
            || !TryReadItems(batch["wallItems"], out var wallItems)
            || roomItems.Length + wallItems.Length > Api.MarketplaceBatchLimit
        )
            return Results.Text("Bad request", statusCode: StatusCodes.Status400BadRequest);

        var floor = marketplace.GetPublicStatsAsync(ProductType.Floor, roomItems, ct);
        var wall = marketplace.GetPublicStatsAsync(ProductType.Wall, wallItems, ct);

        await Task.WhenAll(floor, wall).ConfigureAwait(false);

        return PublicApiResults.Json(
            http,
            new PublicApiMarketplaceStats(
                "OK",
                [.. (await floor.ConfigureAwait(false)).Select(ItemOf)],
                [.. (await wall.ConfigureAwait(false)).Select(ItemOf)]
            )
        );
    }

    /// <summary>The names of one list, <c>[{"item":"throne"}]</c>; a missing list names none.</summary>
    private static bool TryReadItems(JsonNode? node, out ImmutableArray<string> items)
    {
        items = [];

        if (node is null)
            return true;

        if (node is not JsonArray list)
            return false;

        var names = ImmutableArray.CreateBuilder<string>(list.Count);

        foreach (var entry in list)
        {
            if (
                entry is not JsonObject named
                || named["item"] is not JsonValue value
                || !value.TryGetValue<string>(out var name)
            )
                return false;

            names.Add(name);
        }

        items = names.ToImmutable();

        return true;
    }

    private static PublicApiMarketplaceItemStats ItemOf(MarketplacePublicStatsSnapshot stats) =>
        new(
            stats.Item,
            null,
            stats.StatsDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            [
                .. stats.History.Select(day => new PublicApiMarketplaceDay(
                    Text(day.DayOffset),
                    Text(day.AveragePrice),
                    Text(day.SoldItems),
                    Text(day.CreditSum),
                    Text(day.OpenOffers)
                )),
            ],
            stats.SoldItemCount,
            stats.CreditSum,
            stats.AveragePrice,
            stats.TotalOpenOffers,
            stats.CurrentOpenOffers,
            stats.CurrentPrice,
            stats.HistoryLimitInDays
        );

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The body, read up to <see cref="PublicApiConfig.MaxBodyBytes"/> bytes; null for a longer
    /// one, which is refused whole rather than cut into a different document.
    /// </summary>
    private async Task<string?> ReadBodyAsync(HttpContext http, CancellationToken ct)
    {
        var limit = Math.Max(0, Api.MaxBodyBytes);

        if (http.Request.ContentLength > limit)
            return null;

        // One byte past the limit tells a body that is too long from one that just fits.
        var buffer = new byte[limit + 1];
        var read = 0;

        while (read < buffer.Length)
        {
            var count = await http
                .Request.Body.ReadAsync(buffer.AsMemory(read), ct)
                .ConfigureAwait(false);

            if (count == 0)
                break;

            read += count;
        }

        return read > limit ? null : Encoding.UTF8.GetString(buffer, 0, read);
    }
}
