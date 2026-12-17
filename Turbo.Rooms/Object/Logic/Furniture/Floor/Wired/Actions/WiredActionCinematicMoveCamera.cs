using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// "Move Camera to Location": over how long (ms), the easing (1 to 4; 0 is linear too) and
/// whether the target is a user. The client is sent where the target is now, in thousandths of a
/// tile, and goes there even when the target moves on. Needs the camera controlled.
/// </summary>
[RoomObjectLogic("wf_act_cine_move_camera")]
public class WiredActionCinematicMoveCamera(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredCinematicActionLogic(stuffDataFactory, ctx)
{
    private const int PARAM_DURATION = 0;
    private const int PARAM_EASING = 1;
    private const int PARAM_TARGETS_USER = 2;

    private const int MIN_DURATION_MS = 100;
    private const int DEFAULT_DURATION_MS = 800;
    private const int EASING_LINEAR = 1;
    private const int MAX_EASING = 4;

    public override int WiredCode => (int)WiredActionType.CINEMATIC_MOVE_CAMERA;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredRangeParamRule(MIN_DURATION_MS, MAX_ZOOM_DURATION_MS, DEFAULT_DURATION_MS),
            new WiredRangeParamRule(0, MAX_EASING, EASING_LINEAR),
            new WiredBoolParamRule(false),
        ];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() =>
        [WiredSources.Users, WiredSources.Users];

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var target = GetSubjects(ctx, GetIntParamOrDefault(PARAM_TARGETS_USER, false))
            .FirstOrDefault();

        if (target is null)
            return false;

        var (category, objectId) = RoomWiredCinematicSystem.AddressOf(target);

        return await PlayForViewersAsync(
            ctx,
            [
                GetIntParamOrDefault(PARAM_DURATION, DEFAULT_DURATION_MS),
                GetIntParamOrDefault(PARAM_EASING, EASING_LINEAR),
                target.X * 1000,
                target.Y * 1000,
                (int)Math.Round(target.Z.Value * 1000),
                category,
                objectId,
            ],
            needsControl: true,
            ct
        );
    }
}
