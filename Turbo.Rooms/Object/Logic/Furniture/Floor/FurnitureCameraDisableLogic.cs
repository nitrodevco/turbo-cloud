using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// The Camera Disabler (<c>conf_camera_disable</c>). While one in the room is switched on, the
/// last flag of <c>ConfigurationItemStates</c> is set and clients close their camera (official
/// client capture 2026-12-21: switched on, the room was told <c>000000000001</c>, switched off
/// all zeros). Whether Habbo also refuses a photo a client sends anyway was not seen, so the
/// camera's own messages are left as they are.
/// </summary>
[RoomObjectLogic("camera_disable")]
public class FurnitureCameraDisableLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureConfigurationControlLogic(stuffDataFactory, ctx);
