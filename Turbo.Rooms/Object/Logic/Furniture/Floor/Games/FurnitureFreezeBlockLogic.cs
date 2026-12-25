using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// An ice block of the Freeze field (<c>es_box</c>), standing on a Freeze tile. Whole (state 0)
/// it is in the way and stops a blast, which breaks it; broken it can be walked on, and whoever
/// steps onto it takes the power-up it left (<see cref="FreezePowerUpType"/>). Its state is the
/// power-up's thousands and the delay the break is drawn with, then ten thousand more once the
/// power-up is taken, which the game's end does to every broken one. A game's start makes it
/// whole again (official client capture 2026-12-24, qlab-ctx34 g1 to g7 and qlab-ctx37 h1 to h3:
/// 2100, stepped on, 12000; 1100, with nothing on it, stays when stepped on and is 11000 at the
/// end). Using it throws a snowball onto the tile under it.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureFreezeBlockLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFreezeFieldLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "freeze_block";

    private const int WHOLE_STATE = 0;
    private const int STATE_PER_POWER_UP = 1000;

    /// <summary>Added to a power-up's number once it is taken.</summary>
    private const int TAKEN = 10;

    public bool IsWhole => GetState() == WHOLE_STATE;

    /// <summary>What a break left on it; whole once it is taken, and while the block is.</summary>
    private FreezePowerUpType Left =>
        GetState() / STATE_PER_POWER_UP is var number && number <= (int)FreezePowerUpType.Shield
            ? (FreezePowerUpType)number
            : FreezePowerUpType.Whole;

    /// <summary>What lies on it; none once taken, and while it is whole.</summary>
    public FreezePowerUpType PowerUp =>
        Left is var left && left >= FreezePowerUpType.Range ? left : FreezePowerUpType.None;

    public override bool CanWalk() => !IsWhole;

    /// <summary>A blast broke it, leaving <paramref name="powerUp"/>.</summary>
    public async Task BreakAsync(FreezePowerUpType powerUp, int delayMs)
    {
        await ShowAsync((int)powerUp * STATE_PER_POWER_UP + delayMs);

        _ctx.RefreshTile();
    }

    /// <summary>
    /// Any avatar takes the power-up, and only a player of the game gets it: the room's pet walked
    /// over one, and 2100 became 12000 (official client capture 2026-12-24, qlab-ctx37 h1).
    /// </summary>
    public override async Task OnWalkOnAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await base.OnWalkOnAsync(avatar, ct);

        var powerUp = PowerUp;

        if (powerUp == FreezePowerUpType.None || !GameSystem.IsGameInPlay)
            return;

        await TakenAsync(powerUp);
        await FreezeSystem.TakePowerUpAsync(avatar.ObjectId, powerUp, ct);
        await GameSystem.SendGameFurniAsync(ct);
    }

    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        var tile = FurniModule
            .GetFloorItemsOnTile(_ctx.GetTileIdx())
            .Select(item => item.Logic)
            .OfType<FurnitureFreezeTileLogic>()
            .FirstOrDefault();

        if (tile is not null && AvatarModule.TryGetPlayer(ctx.PlayerId, out var player))
            FreezeSystem.Throw(player.ObjectId, tile);

        return Task.CompletedTask;
    }

    /// <summary>
    /// Whole again, but for one an avatar stands on: that one is broken with nothing on it, 1000
    /// (official client capture 2026-12-24, qlab-ctx39 p2, 1/1).
    /// </summary>
    protected override async Task StartAsync()
    {
        if (IsWhole)
            return;

        await ShowAsync(
            AvatarModule.GetAvatarsOnTile(_ctx.GetTileIdx()).Any()
                ? (int)FreezePowerUpType.None * STATE_PER_POWER_UP
                : WHOLE_STATE
        );

        _ctx.RefreshTile();
    }

    protected override Task EndAsync() =>
        Left is var left && left != FreezePowerUpType.Whole ? TakenAsync(left) : Task.CompletedTask;

    private Task TakenAsync(FreezePowerUpType powerUp) =>
        ShowAsync(((int)powerUp + TAKEN) * STATE_PER_POWER_UP);
}
