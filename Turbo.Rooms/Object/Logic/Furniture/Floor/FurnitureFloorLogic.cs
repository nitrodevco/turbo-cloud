using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Events.Avatar;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Object.Logic.Furniture;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

[RoomObjectLogic(DefaultFurnitureLogic.FLOOR)]
public class FurnitureFloorLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureLogic<IRoomFloorItemContext>(stuffDataFactory, ctx),
        IFurnitureFloorLogic
{
    public virtual bool CanStack() => _ctx.Definition.CanStack;

    public virtual bool CanWalk() => _ctx.Definition.CanWalk;

    public virtual bool CanSit() => _ctx.Definition.CanSit;

    public virtual bool CanLay() => _ctx.Definition.CanLay;

    public virtual bool CanStackItem(IRoomFloorItem item) => true;

    public virtual bool StandsOnFloorOnly() => false;

    public virtual bool SetsTileHeight() => false;

    public virtual bool ListensForTileClicks() => false;

    public virtual bool KeepsLying(IRoomAvatar avatar) => false;

    public virtual Rotation? TurnsAvatarTo(IRoomAvatar avatar) => null;

    public override bool CanRoll() => true;

    public virtual Altitude GetPostureOffset() =>
        CanSit() || CanLay() ? GetStackHeight() : Altitude.Zero;

    public override Altitude GetStackHeight() => _ctx.Definition.StackHeight;

    public virtual int GetObjectExtra() => 0;

    public override Task OnStateChangedAsync(CancellationToken ct)
    {
        _ctx.RefreshTile();

        return base.OnStateChangedAsync(ct);
    }

    public virtual Task OnInvokeAsync(IRoomAvatar avatar, CancellationToken ct) =>
        Task.CompletedTask;

    /// <summary>The acting player's avatar, or null when they are not in the room.</summary>
    protected IRoomAvatar? GetAvatar(ActionContext ctx) =>
        AvatarModule.TryGetPlayer(ctx.PlayerId, out var player) ? player : null;

    /// <summary>
    /// Whether the acting player's avatar stands on or next to this item. The client only offers
    /// dice and similar actions from that distance, so the server holds the same line.
    /// </summary>
    protected bool IsAvatarAdjacent(ActionContext ctx)
    {
        var avatar = GetAvatar(ctx);

        if (avatar is null)
            return false;

        return FloorFootprint.Of(_ctx.RoomObject).IsOnOrNextTo(avatar.X, avatar.Y);
    }

    /// <summary>Whether a user, bot or pet stands on one of this item's tiles.</summary>
    protected bool IsStoodOn() =>
        FloorFootprint
            .Of(_ctx.RoomObject)
            .Tiles()
            .Any(tile => AvatarModule.GetAvatarsOnTile(MapModule.ToIdx(tile.X, tile.Y)).Any());

    public virtual Task OnWalkOnAsync(IRoomAvatar avatar, CancellationToken ct) =>
        _ctx.PublishRoomEventAsync(
            new AvatarWalkOnFurniEvent
            {
                RoomId = _ctx.RoomId,
                CausedBy = ActionContext.CreateForAvatar(avatar, _ctx.RoomId),
                ObjectId = avatar.ObjectId,
                FurniId = _ctx.ObjectId,
            },
            ct
        );

    public virtual Task OnWalkOffAsync(IRoomAvatar avatar, CancellationToken ct) =>
        _ctx.PublishRoomEventAsync(
            new AvatarWalkOffFurniEvent
            {
                RoomId = _ctx.RoomId,
                CausedBy = ActionContext.CreateForAvatar(avatar, _ctx.RoomId),
                ObjectId = avatar.ObjectId,
                FurniId = _ctx.ObjectId,
            },
            ct
        );

    public virtual Task OnStepAcrossAsync(IRoomAvatar avatar, CancellationToken ct) =>
        _ctx.PublishRoomEventAsync(
            new AvatarStepOnFurniEvent
            {
                RoomId = _ctx.RoomId,
                CausedBy = ActionContext.CreateForAvatar(avatar, _ctx.RoomId),
                ObjectId = avatar.ObjectId,
                FurniId = _ctx.ObjectId,
            },
            ct
        );
}
