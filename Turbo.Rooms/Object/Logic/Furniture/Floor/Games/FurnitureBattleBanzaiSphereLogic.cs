using System;
using System.Collections.Frozen;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// The Banzai sphere (<c>bb_apparatus</c> and its rare ones): it shows the room's game. 0 with no
/// game running, 1 from a game's start, 3 while the counter that owns it holds it and 2 once a
/// held game goes on: 1 plays the sphere's start again, so a game that goes on would look like
/// one that began (the states as Habbo shows them, told by hand 2026-12-11 and 12; no capture).
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureBattleBanzaiSphereLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx), IRoomGameFurni
{
    public const string LOGIC_NAME = "battlebanzai_sphere";

    /// <summary>The classnames of Sulake's spheres.</summary>
    public static readonly FrozenSet<string> CLASSNAMES = FrozenSet.Create(
        StringComparer.Ordinal,
        "bb_apparatus",
        "bb_apparatus_rc1",
        "nft_bb_apparatus_rc1"
    );

    private const int IDLE_STATE = 0;
    private const int GAME_STATE = 1;
    private const int RESUMED_STATE = 2;
    private const int HELD_STATE = 3;

    protected override StuffPersistanceType _stuffPersistanceType =>
        StuffPersistanceType.RoomActive;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Nobody;

    public Task<bool> OnGameChangedAsync(RoomGameChange change, CancellationToken ct)
    {
        var current = GetState();
        var state =
            !GameSystem.IsGameRunning ? IDLE_STATE
            : GameSystem.IsGamePaused ? HELD_STATE
            : change == RoomGameChange.Started ? GAME_STATE
            : change == RoomGameChange.Held || current == RESUMED_STATE ? RESUMED_STATE
            : GAME_STATE;

        if (current == state)
            return Task.FromResult(false);

        StuffData.SetState(state.ToString());

        return Task.FromResult(true);
    }
}
