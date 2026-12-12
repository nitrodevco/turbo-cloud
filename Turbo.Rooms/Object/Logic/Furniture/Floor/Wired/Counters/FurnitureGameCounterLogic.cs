using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Counters;

/// <summary>
/// The counters that count up and run the room's game (wf_game_upcounter1, wf_game_upcounter2,
/// fball_c26_counterup, fball_c26_standlesscounterup): a counter that counts up like the Small
/// Wired Counter, and goes with the room's game (<c>~clock.is_game_aware</c>, which the official
/// client shows on it and not on the Small Wired Counter): it holds when the game ends.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public sealed class FurnitureGameCounterLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureCounterClockLogic(stuffDataFactory, ctx)
{
    public new const string LOGIC_NAME = "game_up_counter";

    public override bool IsGameAware => true;
}
