using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

[RoomObjectLogic(LOGIC_NAME)]
public class WiredNegativeConditionGroupMember(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : WiredConditionGroupMember(stuffDataFactory, ctx)
{
    public new const string LOGIC_NAME = "wf_cnd_not_in_group";

    public override int WiredCode => (int)WiredConditionType.NOT_ACTOR_IS_GROUP_MEMBER;

    public override bool IsNegative() => true;
}
