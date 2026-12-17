using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>"Zoom Camera": over how long (ms), and to what level (%). Needs the camera controlled.</summary>
[RoomObjectLogic("wf_act_cine_zoom_camera")]
public class WiredActionCinematicZoomCamera(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredCinematicActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.CINEMATIC_ZOOM_CAMERA;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredRangeParamRule(0, MAX_ZOOM_DURATION_MS, DEFAULT_ZOOM_DURATION_MS),
            new WiredRangeParamRule(MIN_ZOOM, MAX_ZOOM, DEFAULT_ZOOM),
        ];

    public override Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct) =>
        PlayForViewersAsync(
            ctx,
            [
                GetIntParamOrDefault(0, DEFAULT_ZOOM_DURATION_MS),
                GetIntParamOrDefault(1, DEFAULT_ZOOM),
            ],
            needsControl: true,
            ct
        );
}
