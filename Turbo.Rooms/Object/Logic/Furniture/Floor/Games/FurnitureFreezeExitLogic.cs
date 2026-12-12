using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Grains.Systems;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// A Freeze exit tile (<c>es_exit</c>): where a player out of lives is put, and anyone standing
/// on the field without playing when a game starts (<see cref="RoomFreezeSystem"/>). It shows
/// state 1 while a game runs, as in Arcturus Morningstar (<c>FreezeGame.setFreezeTileState</c>).
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureFreezeExitLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureFloorLogic(stuffDataFactory, ctx),
        IRoomGameFurni
{
    public const string LOGIC_NAME = "freeze_exit";
    public const string CLASSNAME = "es_exit";

    private const int IDLE_STATE = 0;
    private const int GAME_STATE = 1;

    protected override StuffPersistanceType _stuffPersistanceType =>
        StuffPersistanceType.RoomActive;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Nobody;

    public Task<bool> OnGameChangedAsync(RoomGameChange change, CancellationToken ct)
    {
        var state = GameSystem.IsGameRunning ? GAME_STATE : IDLE_STATE;

        if (GetState() == state)
            return Task.FromResult(false);

        StuffData.SetState(state.ToString());

        return Task.FromResult(true);
    }
}
