using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Turbo.Web.Configuration;

namespace Turbo.Web.Api;

/// <summary>
/// The public API's achievements and badges (Habbo's OpenAPI document):
/// <c>/public/achievements</c>, every achievement with what its levels ask;
/// <c>/public/achievements/{id}</c>, a player's standing in them, which a hidden profile answers
/// too, as Habbo's does (2026-12-13); and <c>/public/badge/owners/{badgeCode}</c>, how many players
/// have a badge, which answers 0 for a badge nobody has or that does not exist, as Habbo's does.
/// </summary>
internal sealed class PublicAchievementsEndpoints(PublicApiReads reads, IOptions<WebConfig> config)
{
    private PublicApiConfig Api => config.Value.PublicApi;

    public void Map(IEndpointRouteBuilder api)
    {
        if (!Api.Enabled)
            return;

        api.MapGet("/public/achievements", All);
        api.MapGet("/public/achievements/{id}", OfPlayerAsync);
        api.MapGet("/public/badge/owners/{badgeCode}", BadgeOwnersAsync);
    }

    private IResult All(HttpContext http)
    {
        ApiCors.AllowOrigin(http, Api.AllowedOrigins);

        return PublicApiResults.Json(http, reads.Achievements());
    }

    private async Task<IResult> OfPlayerAsync(HttpContext http, string id, CancellationToken ct)
    {
        ApiCors.AllowOrigin(http, Api.AllowedOrigins);

        if (!PublicApiResults.TryPlayerId(id, out var playerId, out var invalid))
            return invalid;

        return await reads.FindPlayerAsync(playerId, ct).ConfigureAwait(false) is { } player
            ? PublicApiResults.Json(
                http,
                await reads.AchievementsOfAsync(player.Id, ct).ConfigureAwait(false)
            )
            : PublicApiResults.NotFound();
    }

    private async Task<IResult> BadgeOwnersAsync(
        HttpContext http,
        string badgeCode,
        CancellationToken ct
    )
    {
        ApiCors.AllowOrigin(http, Api.AllowedOrigins);

        return PublicApiResults.Json(
            http,
            await reads.BadgeOwnersAsync(badgeCode, ct).ConfigureAwait(false)
        );
    }
}
