using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Grains.Systems;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// A tile of the Freeze field (<c>es_tile</c>). A player of the game who uses it throws a
/// snowball onto it (<see cref="RoomFreezeSystem.ThrowAsync"/>). Its state is what lies on it:
/// 0 plain ice, a thousand for each tile a lying snowball will reach, 11000 and a delay while a
/// blast shows, as in Arcturus Morningstar (<c>FreezeThrowSnowball</c>).
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureFreezeTileLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "freeze_tile";

    // What lies on it is the running game's, which does not outlive the room.
    protected override StuffPersistanceType _stuffPersistanceType =>
        StuffPersistanceType.RoomActive;

    public RoomObjectId ObjectId => _ctx.ObjectId;
    public int X => _ctx.RoomObject.X;
    public int Y => _ctx.RoomObject.Y;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Everybody;

    /// <inheritdoc cref="FurnitureBattleBanzaiTileLogic.StandsOnFloorOnly"/>
    public override bool StandsOnFloorOnly() => true;

    public override async Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (AvatarModule.TryGetPlayer(ctx.PlayerId, out var player))
            await FreezeSystem.ThrowAsync(player.ObjectId, this, ct);
    }
}
