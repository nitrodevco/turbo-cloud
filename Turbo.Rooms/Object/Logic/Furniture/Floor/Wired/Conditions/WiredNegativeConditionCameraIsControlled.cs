using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

[RoomObjectLogic("wf_cnd_cine_no_camera_control")]
public class WiredNegativeConditionCameraIsControlled(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : WiredConditionCameraIsControlled(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredConditionType.CAMERA_NOT_CONTROLLED;

    public override bool IsNegative() => true;
}
