using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Turbo.Web.Api.Contracts;
using Turbo.Web.Configuration;
using Turbo.WebApi.Docs;

namespace Turbo.Web.Api;

/// <summary>
/// The public API's players (Habbo's OpenAPI document): <c>/public/users?name=</c> and
/// <c>/public/users/{id}</c>, and under a player their <c>friends</c>, <c>groups</c>,
/// <c>badges</c>, <c>rooms</c> and all of it at once, <c>profile</c>. A hidden profile still
/// answers the first two, with less (<see cref="PublicApiUser"/>), and is not found by the rest:
/// "only returned if the user is found and the profile is visible". The errors are Habbo's own
/// (2026-12-13): <c>{"error":"not-found"}</c>, and the <c>errors</c> list for a missing name or
/// an id that cannot be one.
/// </summary>
internal sealed class PublicUsersEndpoints(PublicApiReads reads, IOptions<WebConfig> config)
{
    private const string TAG = "Users";

    private PublicApiConfig Api => config.Value.PublicApi;

    public void Map(IEndpointRouteBuilder api)
    {
        if (!Api.Enabled)
            return;

        api.MapGet("/public/users", ByNameAsync)
            .WithApiDoc(
                new ApiDoc(TAG, "A player by name.")
                {
                    Response = typeof(PublicApiUser),
                    Parameters =
                    [
                        new("name", ApiDocParameterIn.Query, "The player's name.", Required: true),
                    ],
                }
            );
        api.MapGet("/public/users/{id}", ByIdAsync)
            .WithApiDoc(new ApiDoc(TAG, "A player by id.") { Response = typeof(PublicApiUser) });
        api.MapGet(
                "/public/users/{id}/friends",
                List((player, ct) => reads.FriendsAsync(player.Id, ct))
            )
            .WithApiDoc(Listed("A player's friends.", typeof(PublicApiFriend[])));
        api.MapGet(
                "/public/users/{id}/groups",
                List((player, ct) => reads.GroupsOfAsync(player.Id, ct))
            )
            .WithApiDoc(Listed("The groups a player is in.", typeof(PublicApiGroup[])));
        api.MapGet(
                "/public/users/{id}/badges",
                List((player, ct) => reads.BadgesAsync(player.Id, ct))
            )
            .WithApiDoc(Listed("The badges a player has.", typeof(PublicApiBadge[])));
        api.MapGet("/public/users/{id}/rooms", List(RoomsOfAsync))
            .WithApiDoc(Listed("The rooms a player owns.", typeof(PublicApiRoom[])));
        api.MapGet("/public/users/{id}/profile", List(ProfileAsync))
            .WithApiDoc(
                Listed(
                    "A player with their friends, groups, badges and rooms.",
                    typeof(PublicApiProfile)
                )
            );
    }

    /// <summary>The document's entry for what a player's page lists: a 404, not an empty list, for a hidden profile.</summary>
    private static ApiDoc Listed(string summary, Type response) =>
        new(TAG, summary)
        {
            Response = response,
            Description = "404 for no such player and for one whose profile is hidden.",
        };

    private async Task<IResult> ByNameAsync(HttpContext http, string? name, CancellationToken ct)
    {
        ApiCors.AllowOrigin(http, Api.AllowedOrigins);

        if (string.IsNullOrWhiteSpace(name))
            return Results.Json(
                new { errors = new[] { new { param = "name", msg = "user.invalid_name" } } },
                statusCode: 404
            );

        return await reads.FindPlayerAsync(name, ct).ConfigureAwait(false) is { } player
            ? PublicApiResults.Json(http, await reads.UserAsync(player, ct).ConfigureAwait(false))
            : PublicApiResults.NotFound();
    }

    private async Task<IResult> ByIdAsync(HttpContext http, string id, CancellationToken ct)
    {
        ApiCors.AllowOrigin(http, Api.AllowedOrigins);

        if (!PublicApiResults.TryPlayerId(id, out var playerId, out var invalid))
            return invalid;

        return await reads.FindPlayerAsync(playerId, ct).ConfigureAwait(false) is { } player
            ? PublicApiResults.Json(http, await reads.UserAsync(player, ct).ConfigureAwait(false))
            : PublicApiResults.NotFound();
    }

    /// <summary>
    /// What a player's page lists, read once they are found with a visible profile; 404 for no
    /// such player or a hidden profile, not an empty list.
    /// </summary>
    private Func<HttpContext, string, CancellationToken, Task<IResult>> List<T>(
        Func<PublicApiReads.Player, CancellationToken, Task<T>> read
    ) =>
        async (http, id, ct) =>
        {
            ApiCors.AllowOrigin(http, Api.AllowedOrigins);

            if (!PublicApiResults.TryPlayerId(id, out var playerId, out var invalid))
                return invalid;

            return
                await reads.FindPlayerAsync(playerId, ct).ConfigureAwait(false)
                    is { ProfileHidden: false } player
                ? PublicApiResults.Json(http, await read(player, ct).ConfigureAwait(false))
                : PublicApiResults.NotFound();
        };

    private Task<PublicApiRoom[]> RoomsOfAsync(PublicApiReads.Player player, CancellationToken ct)
    {
        var playerId = player.Id;

        return reads.RoomsAsync(room => room.PlayerEntityId == playerId, ct);
    }

    private async Task<PublicApiProfile> ProfileAsync(
        PublicApiReads.Player player,
        CancellationToken ct
    )
    {
        var user = reads.UserAsync(player, ct);
        var groups = reads.GroupsOfAsync(player.Id, ct);
        var badges = reads.BadgesAsync(player.Id, ct);
        var friends = reads.FriendsAsync(player.Id, ct);
        var rooms = RoomsOfAsync(player, ct);

        await Task.WhenAll(user, groups, badges, friends, rooms).ConfigureAwait(false);

        return new PublicApiProfile(
            await user.ConfigureAwait(false),
            await groups.ConfigureAwait(false),
            await badges.ConfigureAwait(false),
            await friends.ConfigureAwait(false),
            await rooms.ConfigureAwait(false)
        );
    }
}
