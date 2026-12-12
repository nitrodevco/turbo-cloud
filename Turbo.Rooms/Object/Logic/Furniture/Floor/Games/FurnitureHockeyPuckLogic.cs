using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// The ice hockey puck (<c>es_puck</c>). To the client it is what the football is, a
/// <c>furniture_pushable</c>, so it is played as one: kicked, dribbled, used, turned and stopped
/// the same way, and it scores in a football goal. Inference: a kick sends it
/// <see cref="PUCK_KICK_STEPS"/> tiles, the first number of its furni data ("9,0,0.2,0.8") where
/// the football's is its 6 ("6,1,0.5,0.5"); there is no official capture, and the other numbers
/// are not read.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureHockeyPuckLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureFootballLogic(stuffDataFactory, ctx)
{
    public new const string LOGIC_NAME = "hockey_puck";
    public const string CLASSNAME = "es_puck";

    public const int PUCK_KICK_STEPS = 9;

    protected override int KickSteps => PUCK_KICK_STEPS;
}
