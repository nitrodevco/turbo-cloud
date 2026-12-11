using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// A football goal (<c>fball_goal_r</c>, <c>_g</c>, <c>_b</c>, <c>_y</c>; its furni data's
/// <c>customparams</c> the team, 1 to 4). It does nothing itself: the ball
/// (<see cref="FurnitureFootballLogic"/>) asks whether it may roll in and whose goal it rolled
/// into. A ball comes in by the front only, as in Arcturus Morningstar
/// (<c>InteractionFootball.validMove</c>): a goal turned north takes a ball going south, south
/// east or south west, and so round. Inference: no official capture of a goal.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureFootballGoalLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "football_goal";

    public GameTeamType Team =>
        GameFurniture.TryParseFootballGoal(_ctx.Definition.Name, out var team)
            ? team
            : GameTeamType.None;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Nobody;

    /// <summary>Whether the goal stands on a tile.</summary>
    public bool Covers(int x, int y) =>
        FloorFootprint.Of((IRoomFloorItem)_ctx.RoomObject).DistanceTo(x, y) == 0;

    /// <summary>Whether a ball going <paramref name="direction"/> comes in by the front.</summary>
    public bool Admits((int X, int Y) direction) =>
        _ctx.RoomObject.Rotation switch
        {
            Rotation.North => direction.Y > 0,
            Rotation.East => direction.X < 0,
            Rotation.South => direction.Y < 0,
            Rotation.West => direction.X > 0,
            _ => false,
        };
}
