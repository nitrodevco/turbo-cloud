using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Systems;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// What the Freeze field is made of: its tiles (<see cref="FurnitureFreezeTileLogic"/>) and the ice
/// blocks on them (<see cref="FurnitureFreezeBlockLogic"/>). Their states are the running game's
/// (<see cref="RoomFreezeSystem"/>), go to the room with its other furni on the beat, and all of
/// them do at a start, changed or not (official client capture 2026-12-24, qlab-ctx31 f6,
/// qlab-ctx34 g17 and qlab-ctx37 h1).
/// </summary>
public abstract class FurnitureFreezeFieldLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx), IRoomGameFurni
{
    /// <summary>A state set without telling the room, which goes out with the game's next update.</summary>
    private bool _pending;

    // What lies on it is the running game's, which does not outlive the room.
    protected override StuffPersistanceType _stuffPersistanceType =>
        StuffPersistanceType.RoomActive;

    public RoomObjectId ObjectId => _ctx.ObjectId;
    public int X => _ctx.RoomObject.X;
    public int Y => _ctx.RoomObject.Y;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Everybody;

    /// <summary>
    /// The game's alone to change, as a Banzai tile is: Toggle Furni State did nothing to a block,
    /// with a game on or none (official client capture 2026-12-24, qlab-ctx31 f1 and f14,
    /// qlab-ctx37 h7).
    /// </summary>
    public override bool CanChangeState() => false;

    public async Task<bool> OnGameChangedAsync(RoomGameChange change, CancellationToken ct)
    {
        if (change == RoomGameChange.Started)
        {
            await StartAsync();

            _pending = true;
        }
        else if (change == RoomGameChange.Ended)
            await EndAsync();

        if (!_pending)
            return false;

        _pending = false;

        return true;
    }

    /// <summary>A game started: the state it starts with.</summary>
    protected abstract Task StartAsync();

    /// <summary>The game ended.</summary>
    protected virtual Task EndAsync() => Task.CompletedTask;

    /// <summary>Sets the state at once and leaves it to the game to tell the room.</summary>
    internal async Task ShowAsync(int state)
    {
        await SetStateAsync(state, refresh: false);

        _pending = true;
    }
}
