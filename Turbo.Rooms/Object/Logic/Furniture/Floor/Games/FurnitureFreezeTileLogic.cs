using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Grains.Systems;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// A tile of the Freeze field (<c>es_tile</c>). A player of the game who uses it throws a
/// snowball onto it (<see cref="RoomFreezeSystem.Throw"/>). Its state is what it shows, in
/// thousands, and the delay the client draws it with, in milliseconds: 0 plain ice, 1000 and up a
/// snowball in the air, 11000 and the delay a blast, which it keeps until the next one. A game's
/// start takes the thousands off and leaves the delay: 11200 became 200, and that stayed 200 at
/// the start after it (official client capture 2026-12-24, qlab-ctx34 g17 and g19).
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureFreezeTileLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureFreezeFieldLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "freeze_tile";

    private const int STATE_PER_SHOWN = 1000;

    /// <inheritdoc cref="FurnitureBattleBanzaiTileLogic.StandsOnFloorOnly"/>
    public override bool StandsOnFloorOnly() => true;

    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (AvatarModule.TryGetPlayer(ctx.PlayerId, out var player))
            FreezeSystem.Throw(player.ObjectId, this);

        return Task.CompletedTask;
    }

    /// <summary>
    /// Furni State Is Changed fires for every tile, also one whose state stays (3/3, qlab-ctx31 f6
    /// and qlab-ctx34 g20 and g21).
    /// </summary>
    protected override Task StartAsync() => ShowAsync(GetState() % STATE_PER_SHOWN);
}
