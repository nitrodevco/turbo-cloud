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

/// <summary>
/// "Stop Camera Control": gives the users their camera back, zooming back over the first param's
/// time, and with the second also ends the effects that need no control.
/// </summary>
[RoomObjectLogic("wf_act_cine_stop_camera")]
public class WiredActionCinematicStopCamera(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredCinematicActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.CINEMATIC_STOP_CAMERA;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredRangeParamRule(0, MAX_ZOOM_DURATION_MS, DEFAULT_ZOOM_DURATION_MS),
            // A fresh box ends the effects too (official client capture 2026-12-21).
            new WiredBoolParamRule(true),
        ];

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var zoomBackMs = GetIntParamOrDefault(0, DEFAULT_ZOOM_DURATION_MS);
        var stopEffects = GetIntParamOrDefault(1, true);
        var viewers = GetViewers(ctx);

        foreach (var viewer in viewers)
            await CinematicSystem.StopAsync(viewer, zoomBackMs, stopEffects, ct);

        return viewers.Count > 0;
    }
}
