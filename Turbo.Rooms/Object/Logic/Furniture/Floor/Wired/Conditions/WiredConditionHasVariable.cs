using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

/// <summary>True when the selected targets hold a value for the picked variable.</summary>
[RoomObjectLogic("wf_cnd_has_var")]
public class WiredConditionHasVariable(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredConditionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredConditionType.var_4934;

    protected override bool AllowsWallFurni => true;

    // The variables quantifier, as Variable Value's (official client capture: over an empty
    // selection "all" passes and "any" blocks, for both boxes).
    protected override WiredQuantifierType QuantifierType => WiredQuantifierType.Variables;

    public override int GetMaxVariableIds() => 1;

    // Furni, user or context, never global: nothing holds a global variable, and the editor
    // adds the context source alone (habbo-js conditions/ObfDefaultConditionType_X1P.js
    // getCustomSourcesForMergedType).
    public override List<IWiredParamRule> GetIntParamRules() =>
        [WiredRules.HeldVariableTarget(WiredVariableTargetType.User)];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots() =>
        AllVariablesContext();

    protected override bool EvaluateCore(IWiredProcessingContext ctx)
    {
        var variable = GetVariable(0);

        if (variable is null)
            return false;

        var targetType = GetTargetType(variable, 0);

        if (WiredRules.IsAlwaysHeld(targetType))
            return true;

        var targets = GetTargetIds(targetType, ctx.GetSelection(this));

        return Quantify(
            targets.Select(id => ReadVariable(variable, targetType, id) is not null),
            QuantifierRequiresAll
        );
    }
}
