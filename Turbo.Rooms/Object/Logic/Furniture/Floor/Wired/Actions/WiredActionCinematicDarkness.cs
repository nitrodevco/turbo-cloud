using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// "Darkness &amp; Spotlight" (habbo-js 140 <c>UnknownDefaultActionType_85751c</c>): darkens the
/// users' room but for a light around one furni or user. Params: on or off, the darkness (%) and
/// the light's radius (tiles), each a number or a variable (switch, number, target), the light's
/// shape and edge, the transition, and whether the light's target is a user. Furni slots: where
/// the darkness variable is read, where the radius variable is read, the target; the user slots
/// are the same after the first, who sees it. Works without the camera controlled.
/// </summary>
[RoomObjectLogic("wf_act_cine_darkness")]
public class WiredActionCinematicDarkness(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredCinematicActionLogic(stuffDataFactory, ctx)
{
    private const int PARAM_OFF = 0;
    private const int PARAM_AMOUNT_IS_VARIABLE = 1;
    private const int PARAM_AMOUNT = 2;
    private const int PARAM_AMOUNT_TARGET = 3;
    private const int PARAM_RADIUS_IS_VARIABLE = 4;
    private const int PARAM_RADIUS = 5;
    private const int PARAM_RADIUS_TARGET = 6;
    private const int PARAM_SHAPE = 7;
    private const int PARAM_EDGE = 8;
    private const int PARAM_SLOW = 9;
    private const int PARAM_TARGETS_USER = 10;

    private const int VARIABLE_AMOUNT = 0;
    private const int VARIABLE_RADIUS = 1;

    private const int SLOT_TARGET_FURNI = 2;
    private const int SLOT_TARGET_USERS = 3;

    // The defaults are a fresh box's (official client capture 2026-12-21).
    private const int MAX_AMOUNT = 100;
    private const int DEFAULT_AMOUNT = 90;
    private const int MIN_RADIUS = 1;
    private const int MAX_RADIUS = 25;
    private const int DEFAULT_RADIUS = 6;
    private const int MAX_EDGE = 2;
    private const int DEFAULT_EDGE = 2;

    // No object has this id: a darkness without a light.
    private const int NO_TARGET = -1;

    public override int WiredCode => (int)WiredActionType.CINEMATIC_DARKNESS;

    protected override bool AllowsWallFurni => true;

    public override int GetMaxVariableIds() => 2;

    protected override bool HasPositionalVariableIds => true;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredBoolParamRule(false),
            new WiredBoolParamRule(false),
            new WiredRangeParamRule(0, MAX_AMOUNT, DEFAULT_AMOUNT),
            WiredRules.VariableTarget(WiredVariableTargetType.Context),
            new WiredBoolParamRule(false),
            new WiredRangeParamRule(MIN_RADIUS, MAX_RADIUS, DEFAULT_RADIUS),
            WiredRules.VariableTarget(WiredVariableTargetType.Context),
            new WiredEnumParamRule<WiredSpotlightShapeType>(
                WiredSpotlightShapeType.IsometricAndObjectsInArea
            ),
            new WiredRangeParamRule(0, MAX_EDGE, DEFAULT_EDGE),
            new WiredBoolParamRule(false),
            new WiredBoolParamRule(true),
        ];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() =>
        [
            WiredSources.FurniOrSecondary.DefaultingTo(WiredFurniSourceType.TriggeredItem),
            WiredSources.FurniOrSecondary.DefaultingTo(WiredFurniSourceType.TriggeredItem),
            WiredSources.FurniOrSecondary,
        ];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() =>
        [WiredSources.Users, WiredSources.Users, WiredSources.Users, WiredSources.Users];

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots() =>
        AllVariablesContext();

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        long amount = GetIntParamOrDefault(PARAM_AMOUNT, DEFAULT_AMOUNT);
        long radius = GetIntParamOrDefault(PARAM_RADIUS, DEFAULT_RADIUS);
        var off = GetIntParamOrDefault(PARAM_OFF, false);

        if (
            !off
            && GetIntParamOrDefault(PARAM_AMOUNT_IS_VARIABLE, false)
            && !TryReadVariableOperand(
                VARIABLE_AMOUNT,
                PARAM_AMOUNT_TARGET,
                GetMergedSelection(ctx, 0, 1),
                out amount
            )
        )
            return false;

        if (
            !off
            && GetIntParamOrDefault(PARAM_RADIUS_IS_VARIABLE, false)
            && !TryReadVariableOperand(
                VARIABLE_RADIUS,
                PARAM_RADIUS_TARGET,
                GetMergedSelection(ctx, 1, 2),
                out radius
            )
        )
            return false;

        var target = GetSubjects(
                ctx,
                GetIntParamOrDefault(PARAM_TARGETS_USER, true),
                SLOT_TARGET_FURNI,
                SLOT_TARGET_USERS
            )
            .FirstOrDefault();
        var (category, objectId) = target is null
            ? (0, NO_TARGET)
            : RoomWiredCinematicSystem.AddressOf(target);

        return await PlayForViewersAsync(
            ctx,
            [
                off ? 1 : 0,
                // A variable can hold any number; these are what the client takes.
                (int)Math.Clamp(amount, 0, MAX_AMOUNT),
                (int)Math.Clamp(radius, MIN_RADIUS, MAX_RADIUS),
                (int)GetIntParamOrDefault(
                    PARAM_SHAPE,
                    WiredSpotlightShapeType.IsometricAndObjectsInArea
                ),
                GetIntParamOrDefault(PARAM_EDGE, DEFAULT_EDGE),
                GetIntParamOrDefault(PARAM_SLOW, false) ? 1 : 0,
                category,
                objectId,
            ],
            needsControl: false,
            ct
        );
    }
}
