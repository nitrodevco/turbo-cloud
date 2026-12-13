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
/// The public API's room (Habbo's OpenAPI document): <c>/public/rooms/{roomId}</c>, "a public
/// room". A room shows here when the navigator lists it to anyone
/// (<see cref="PublicApiReads.RoomsAsync"/>); the rooms a player owns are with the player
/// (<see cref="PublicUsersEndpoints"/>). The error is that of an official client capture of this
/// endpoint (2026-10-16): <c>{"error":"not-found"}</c> for no such room.
/// </summary>
internal sealed class PublicRoomsEndpoints(PublicApiReads reads, IOptions<WebConfig> config)
{
    private const string TAG = "Rooms";

    private PublicApiConfig Api => config.Value.PublicApi;

    public void Map(IEndpointRouteBuilder api)
    {
        if (!Api.Enabled)
            return;

        api.MapGet("/public/rooms/{roomId:int}", RoomAsync)
            .WithApiDoc(new ApiDoc(TAG, "A room.") { Response = typeof(PublicApiRoom) });
    }

    // A plain GET without headers of its own, so a browser asks no preflight; it only needs
    // leave to read the answer.
    private async Task<IResult> RoomAsync(HttpContext http, int roomId, CancellationToken ct)
    {
        ApiCors.AllowOrigin(http, Api.AllowedOrigins);

        var rooms = await reads.RoomsAsync(room => room.Id == roomId, ct).ConfigureAwait(false);

        return rooms.Length == 0
            ? PublicApiResults.NotFound()
            : PublicApiResults.Json(http, rooms[0]);
    }
}
