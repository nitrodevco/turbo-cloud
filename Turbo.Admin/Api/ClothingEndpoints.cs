using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Turbo.Admin.Api.Contracts;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Api;

/// <summary>
/// Clothing made of the hotel's own bundles (<see cref="IGamedataClothingService"/>): those nobody
/// can wear yet and what each would make, for staff with <c>admin.gamedata.view</c>, and making
/// the pieces, which needs <c>gamedata.manage</c> as well. The pieces themselves are figure data
/// (<c>/gamedata/figures</c>).
/// </summary>
internal sealed class ClothingEndpoints(IGamedataClothingService clothing)
{
    private const string NO_ACCESS = "You can't see the gamedata.";
    private const string NO_MANAGE = "You can't change the gamedata.";

    public void Map(RouteGroupBuilder secured)
    {
        var group = secured
            .MapGroup("/gamedata/clothing")
            .RequirePermission(PermissionNodes.Admin.GAMEDATA_VIEW, NO_ACCESS)
            .RequirePermissionToChange(PermissionNodes.Gamedata.MANAGE, NO_MANAGE);

        group.MapGet("/unworn", async (CancellationToken ct) =>
            Results.Ok(await clothing.ListUnwornAsync(ct).ConfigureAwait(false))
        );
        group.MapGet("/bundles/{name}", BundleAsync);
        group.MapPost("/", MakeAsync);
    }

    private async Task<IResult> BundleAsync(string name, CancellationToken ct)
    {
        try
        {
            return await clothing.GetAsync(name, ct).ConfigureAwait(false) is { } bundle
                ? Results.Ok(bundle)
                : AdminResults.Error(
                    StatusCodes.Status404NotFound,
                    $"There is no clothing bundle {name} on this server."
                );
        }
        catch (ArgumentException ex)
        {
            return AdminResults.Error(StatusCodes.Status422UnprocessableEntity, ex.Message);
        }
    }

    private async Task<IResult> MakeAsync(
        ClothingMakeRequest request,
        HttpContext http,
        CancellationToken ct
    )
    {
        try
        {
            return Results.Ok(
                new
                {
                    ids = await clothing
                        .MakeAsync(
                            [.. (request.Pieces ?? []).Select(x => x.ToDraft())],
                            request.FurnitureId,
                            AdminIdentity.Of(http).PlayerId,
                            ct
                        )
                        .ConfigureAwait(false),
                }
            );
        }
        catch (ArgumentException ex)
        {
            return AdminResults.Error(StatusCodes.Status400BadRequest, ex.Message);
        }
    }
}
