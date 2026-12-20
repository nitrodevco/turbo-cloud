using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace Turbo.Rooms.Grains;

public sealed partial class RoomGrain
{
    public async Task<ImmutableArray<WiredStackSnapshot>?> GetWiredStacksAsync(
        ActionContext ctx,
        CancellationToken ct
    )
    {
        if (!await CanReadWiredAsync(ctx, ct) || !await HasVirtualWiredNodeAsync(ctx))
            return null;

        return WiredSystem.GetStackSnapshots();
    }

    public async Task<VirtualWiredItemSnapshot?> AddVirtualWiredItemAsync(
        ActionContext ctx,
        int stackId,
        int definitionId,
        int? position,
        CancellationToken ct
    )
    {
        if (
            !await CanBuildVirtualWiredAsync(ctx, ct)
            || stackId > 0
            || _definitionProvider.TryGetDefinition(definitionId)
                is not { ProductType: ProductType.Floor } definition
        )
            return null;

        var item = await WiredSystem.AddVirtualItemAsync(
            stackId == 0 ? WiredSystem.NextVirtualStackId() : stackId,
            definition,
            ctx.PlayerId,
            ct,
            position: position
        );

        return item is null ? null : WiredSystem.GetVirtualItemSnapshot(item.ObjectId);
    }

    public async Task<bool> MoveVirtualWiredItemAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        int stackId,
        int position,
        CancellationToken ct
    ) =>
        stackId <= 0
        && await CanBuildVirtualWiredAsync(ctx, ct)
        && await WiredSystem.MoveVirtualItemAsync(
            ctx,
            itemId,
            stackId == 0 ? WiredSystem.NextVirtualStackId() : stackId,
            position,
            ct
        );

    public async Task<bool> RemoveVirtualWiredItemAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        CancellationToken ct
    ) =>
        await CanBuildVirtualWiredAsync(ctx, ct)
        && await WiredSystem.RemoveVirtualItemAsync(ctx, itemId, ct);

    public async Task<ImmutableArray<WiredActivitySnapshot>?> GetVirtualWiredActivityAsync(
        ActionContext ctx,
        CancellationToken ct
    )
    {
        if (!await CanReadWiredAsync(ctx, ct) || !await HasVirtualWiredNodeAsync(ctx))
            return null;

        return WiredSystem.GetVirtualActivity();
    }

    public async Task<bool> TestWiredTriggerAsync(
        ActionContext ctx,
        RoomObjectId triggerId,
        CancellationToken ct
    ) => await CanBuildVirtualWiredAsync(ctx, ct) && WiredSystem.QueueTestRun(ctx, triggerId);

    /// <summary>
    /// Whether the caller may add, move and remove virtual wired here: the room lets them modify
    /// its wired, and they hold <see cref="PermissionNodes.Wired.VIRTUAL"/>.
    /// </summary>
    internal async Task<bool> CanBuildVirtualWiredAsync(ActionContext ctx, CancellationToken ct) =>
        await CanModifyWiredAsync(ctx, ct) && await HasVirtualWiredNodeAsync(ctx);

    private Task<bool> HasVirtualWiredNodeAsync(ActionContext ctx) =>
        SecurityModule.HasPermissionAsync(ctx.PlayerId, PermissionNodes.Wired.VIRTUAL);
}
