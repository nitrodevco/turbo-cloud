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

/// <summary>"Camera Shake": how long (ms), and how strong (pixels). Needs the camera controlled.</summary>
[RoomObjectLogic("wf_act_cine_camera_shake")]
public class WiredActionCinematicCameraShake(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredCinematicActionLogic(stuffDataFactory, ctx)
{
    private const int DEFAULT_DURATION_MS = 1000;
    private const int MAX_STRENGTH = 20;
    private const int DEFAULT_STRENGTH = 8;

    public override int WiredCode => (int)WiredActionType.CINEMATIC_CAMERA_SHAKE;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredRangeParamRule(0, MAX_DURATION_MS, DEFAULT_DURATION_MS),
            new WiredRangeParamRule(1, MAX_STRENGTH, DEFAULT_STRENGTH),
        ];

    public override Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct) =>
        PlayForViewersAsync(
            ctx,
            [
                GetIntParamOrDefault(0, DEFAULT_DURATION_MS),
                GetIntParamOrDefault(1, DEFAULT_STRENGTH),
            ],
            needsControl: true,
            ct
        );
}
