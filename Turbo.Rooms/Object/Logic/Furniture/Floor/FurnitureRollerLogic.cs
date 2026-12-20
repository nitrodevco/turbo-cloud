using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Events.RoomItem;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

[RoomObjectLogic("roller")]
public class FurnitureRollerLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Nobody;

    public override bool CanRoll() => false;

    /// <summary>
    /// A roller carries furni one tile across and no other roller. A new item has no logic yet
    /// when it is placed, so only one already in the room is known for a roller.
    /// </summary>
    public override bool CanStackItem(IRoomFloorItem item) =>
        item.Definition.Width <= 1
        && item.Definition.Length <= 1
        && item.Logic is not FurnitureRollerLogic;

    public override async Task OnAttachAsync(CancellationToken ct)
    {
        await base.OnAttachAsync(ct);

        await AnnounceAsync(ActionContext.CreateForSystem(_ctx.RoomId), ct);
    }

    public override async Task OnDetachAsync(CancellationToken ct)
    {
        await base.OnDetachAsync(ct);

        await AnnounceAsync(ActionContext.CreateForSystem(_ctx.RoomId), ct);
    }

    public override async Task OnMoveAsync(ActionContext ctx, int prevIdx, CancellationToken ct)
    {
        await base.OnMoveAsync(ctx, prevIdx, ct);

        await AnnounceAsync(ctx, ct);
    }

    // The roller system looks for its rollers and controllers again.
    private Task AnnounceAsync(ActionContext causedBy, CancellationToken ct) =>
        _ctx.PublishRoomEventAsync(
            new RoomRollerChangedEvent
            {
                RoomId = _ctx.RoomId,
                CausedBy = causedBy,
                ObjectId = _ctx.ObjectId,
            },
            ct
        );
}
