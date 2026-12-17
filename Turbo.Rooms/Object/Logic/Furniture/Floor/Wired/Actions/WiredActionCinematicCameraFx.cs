using System;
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
/// "Camera FX": the effect, its duration (ms; 0 stays active, for the four that can), its
/// strength (%) and, for Shock, whether the screen shakes. Dizzy, Blind / Flash and Blur need
/// the camera controlled.
/// </summary>
[RoomObjectLogic("wf_act_cine_camera_fx")]
public class WiredActionCinematicCameraFx(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredCinematicActionLogic(stuffDataFactory, ctx)
{
    private const int PARAM_TYPE = 0;
    private const int PARAM_DURATION = 1;
    private const int PARAM_STRENGTH = 2;
    private const int PARAM_SHAKE = 3;

    private const int MIN_DURATION_MS = 1000;
    private const int MAX_STRENGTH = 100;
    private const int DEFAULT_STRENGTH = 50;

    public override int WiredCode => (int)WiredActionType.CINEMATIC_CAMERA_FX;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredEnumParamRule<WiredCameraFxType>(WiredCameraFxType.Damage),
            new WiredRangeParamRule(0, MAX_DURATION_MS, MIN_DURATION_MS),
            new WiredRangeParamRule(0, MAX_STRENGTH, DEFAULT_STRENGTH),
            new WiredBoolParamRule(false),
        ];

    public override Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var type = GetIntParamOrDefault(PARAM_TYPE, WiredCameraFxType.Damage);
        var durationMs = GetIntParamOrDefault(PARAM_DURATION, MIN_DURATION_MS);

        if (durationMs != 0 || !CanStayActive(type))
            durationMs = Math.Max(MIN_DURATION_MS, durationMs);

        var shakes = type == WiredCameraFxType.Shock && GetIntParamOrDefault(PARAM_SHAKE, false);

        return PlayForViewersAsync(
            ctx,
            [
                (int)type,
                durationMs,
                GetIntParamOrDefault(PARAM_STRENGTH, DEFAULT_STRENGTH),
                shakes ? 1 : 0,
            ],
            NeedsControl(type),
            ct
        );
    }

    private static bool CanStayActive(WiredCameraFxType type) =>
        type
            is WiredCameraFxType.Poison
                or WiredCameraFxType.Dizzy
                or WiredCameraFxType.LowHealth
                or WiredCameraFxType.Blur;

    private static bool NeedsControl(WiredCameraFxType type) =>
        type is WiredCameraFxType.Dizzy or WiredCameraFxType.Flash or WiredCameraFxType.Blur;
}
