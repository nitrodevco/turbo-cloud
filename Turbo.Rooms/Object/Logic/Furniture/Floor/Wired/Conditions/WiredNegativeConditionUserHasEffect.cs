using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

[RoomObjectLogic("wf_cnd_not_user_has_effect")]
public class WiredNegativeConditionUserHasEffect(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : WiredConditionUserHasEffect(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredConditionType.USER_HAS_NO_EFFECT;

    public override bool IsNegative() => true;
}
