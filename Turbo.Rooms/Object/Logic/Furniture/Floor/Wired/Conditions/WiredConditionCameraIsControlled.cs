using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

/// <summary>"Camera is Controlled": wired controls the camera of every user.</summary>
[RoomObjectLogic("wf_cnd_cine_camera_controlled")]
public class WiredConditionCameraIsControlled(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredConditionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredConditionType.CAMERA_IS_CONTROLLED;

    // Habbo shows the users' "all / any" radio (official client capture 2026-12-21).
    protected override WiredQuantifierType QuantifierType => WiredQuantifierType.Users;

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    protected override bool EvaluateCore(IWiredProcessingContext ctx) =>
        Quantify(
            GetUsers(ctx.GetSelection(this))
                .Select(user =>
                    user is IRoomPlayer player && CinematicSystem.IsControlled(player.PlayerId)
                ),
            QuantifierRequiresAll
        );
}
