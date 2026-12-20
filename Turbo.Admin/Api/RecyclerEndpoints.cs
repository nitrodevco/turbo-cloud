using System.Threading;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Catalog;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Api;

/// <summary>
/// The recycler's prize table (<c>/api/admin/recycler</c>): its levels and the furni of each.
/// For staff with <c>admin.catalog.view</c>, as the catalogue the recycler is a page of;
/// changing it needs <c>catalog.manage</c> as well. A level's odds change; a prize is added or
/// removed, never changed. A change the table refuses answers 400 with why.
/// </summary>
internal sealed class RecyclerEndpoints(AdminRecyclerEditor editor, IGrainFactory grainFactory)
{
    private const string NO_ACCESS = "You can't see the recycler's prizes.";
    private const string NO_MANAGE = "You can't change the recycler's prizes.";

    public void Map(RouteGroupBuilder secured)
    {
        var group = secured
            .MapGroup("/recycler")
            .RequirePermission(PermissionNodes.Admin.CATALOG_VIEW, NO_ACCESS)
            .RequirePermissionToChange(PermissionNodes.Catalog.MANAGE, NO_MANAGE);

        group.MapGet("/", async (HttpContext http, CancellationToken ct) =>
            Results.Ok(
                (await editor.ListAsync(ct).ConfigureAwait(false)) with
                {
                    CanManage = await grainFactory
                        .HoldsAsync(http, PermissionNodes.Catalog.MANAGE, ct)
                        .ConfigureAwait(false),
                }
            )
        );
        group.MapPost(
            "/levels",
            (RecyclerLevelRequest request, HttpContext http, CancellationToken ct) =>
                ContentAccess.ChangeAsync(async () =>
                    AdminResults.Saved(
                        await editor
                            .SaveLevelAsync(0, request, ContentAccess.Actor(http), ct)
                            .ConfigureAwait(false)
                    )
                )
        );
        group.MapPut(
            "/levels/{id:int}",
            (int id, RecyclerLevelRequest request, HttpContext http, CancellationToken ct) =>
                ContentAccess.ChangeAsync(async () =>
                    AdminResults.Saved(
                        await editor
                            .SaveLevelAsync(id, request, ContentAccess.Actor(http), ct)
                            .ConfigureAwait(false)
                    )
                )
        );
        group.MapDelete("/levels/{id:int}", (int id, HttpContext http, CancellationToken ct) =>
            ContentAccess.ChangeAsync(async () =>
                AdminResults.Removed(
                    await editor
                        .DeleteLevelAsync(id, ContentAccess.Actor(http), ct)
                        .ConfigureAwait(false)
                )
            )
        );
        group.MapPost(
            "/prizes",
            (RecyclerPrizeRequest request, HttpContext http, CancellationToken ct) =>
                ContentAccess.ChangeAsync(async () =>
                    AdminResults.Saved(
                        await editor
                            .SavePrizeAsync(0, request, ContentAccess.Actor(http), ct)
                            .ConfigureAwait(false)
                    )
                )
        );
        group.MapDelete("/prizes/{id:int}", (int id, HttpContext http, CancellationToken ct) =>
            ContentAccess.ChangeAsync(async () =>
                AdminResults.Removed(
                    await editor
                        .DeletePrizeAsync(id, ContentAccess.Actor(http), ct)
                        .ConfigureAwait(false)
                )
            )
        );
    }
}
