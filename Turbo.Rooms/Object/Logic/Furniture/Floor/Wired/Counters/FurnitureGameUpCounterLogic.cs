using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Counters;

/// <summary>
/// The counters that count up and are no wired furni (<c>fball_c26_counterup</c>,
/// <c>fball_c26_standlesscounterup</c>): the Wired Game Counter under another look, with its
/// start, hold and reset, and like it they start, hold and end the room's game.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public sealed class FurnitureGameUpCounterLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureGameCounterLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "game_upcounter";

    /// <summary>The classnames of Sulake's game counters that count up.</summary>
    public static readonly string[] CLASSNAMES =
    [
        "fball_c26_counterup",
        "fball_c26_standlesscounterup",
    ];
}
