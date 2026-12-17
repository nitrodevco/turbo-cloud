using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

[RoomObjectLogic(LOGIC_NAME)]
public class WiredNegativeConditionItemMatches(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : WiredConditionItemMatches(stuffDataFactory, ctx)
{
    public new const string LOGIC_NAME = "wf_cnd_not_match_snap";

    public override int WiredCode => (int)WiredConditionType.NOT_STATES_MATCH;

    public override bool IsNegative() => true;
}
