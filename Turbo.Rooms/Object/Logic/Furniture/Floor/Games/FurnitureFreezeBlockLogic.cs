using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Grains.Systems;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// An ice block of the Freeze field (<c>es_box</c>), standing on a Freeze tile. Whole (state 0)
/// it is in the way and stops a blast, which breaks it; broken it can be walked on, and a player
/// of the game who steps onto it takes the power-up it left
/// (<see cref="FreezePowerUpType"/>). Its state is the power-up's thousands and the delay the
/// break is drawn with, then ten thousand more once the power-up is taken. A game's start makes
/// it whole again. Using it throws a snowball onto the tile under it. As in Arcturus Morningstar
/// (<c>InteractionFreezeBlock</c>).
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureFreezeBlockLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx), IRoomGameFurni
{
    public const string LOGIC_NAME = "freeze_block";
    public const string CLASSNAME = "es_box";

    private const int STATE_PER_POWER_UP = 1000;

    /// <summary>Added to a power-up's number once it is taken.</summary>
    private const int TAKEN = 10;

    // Broken or whole is the running game's, which does not outlive the room.
    protected override StuffPersistanceType _stuffPersistanceType =>
        StuffPersistanceType.RoomActive;

    public RoomObjectId ObjectId => _ctx.ObjectId;

    public bool IsWhole => GetState() == 0;

    /// <summary>What lies on it; none once taken, and while it is whole.</summary>
    public FreezePowerUpType PowerUp =>
        GetState() / STATE_PER_POWER_UP is var number
        && number >= (int)FreezePowerUpType.Range
        && number <= (int)FreezePowerUpType.Shield
            ? (FreezePowerUpType)number
            : FreezePowerUpType.None;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Everybody;

    public override bool CanToggle() => false;

    public override bool CanWalk() => !IsWhole;

    /// <summary>A blast broke it, leaving <paramref name="powerUp"/>.</summary>
    public async Task BreakAsync(FreezePowerUpType powerUp, int delayMs)
    {
        await SetStateAsync((int)powerUp * STATE_PER_POWER_UP + delayMs);

        _ctx.RefreshTile();
    }

    public override async Task OnWalkOnAsync(IRoomAvatarContext ctx, CancellationToken ct)
    {
        await base.OnWalkOnAsync(ctx, ct);

        var powerUp = PowerUp;

        if (
            powerUp != FreezePowerUpType.None
            && await FreezeSystem.TakePowerUpAsync(ctx.ObjectId, powerUp, _ctx.ObjectId, ct)
        )
            await SetStateAsync(((int)powerUp + TAKEN) * STATE_PER_POWER_UP);
    }

    public override async Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        var tile = FurniModule
            .GetFloorItemsOnTile(MapModule.ToIdx(_ctx.RoomObject.X, _ctx.RoomObject.Y))
            .Select(item => item.Logic)
            .OfType<FurnitureFreezeTileLogic>()
            .FirstOrDefault();

        if (tile is not null && AvatarModule.TryGetPlayer(ctx.PlayerId, out var player))
            await FreezeSystem.ThrowAsync(player.ObjectId, tile, ct);
    }

    public Task<bool> OnGameChangedAsync(RoomGameChange change, CancellationToken ct)
    {
        if (change != RoomGameChange.Started || IsWhole)
            return Task.FromResult(false);

        StuffData.SetState("0");
        _ctx.RefreshTile();

        return Task.FromResult(true);
    }
}
