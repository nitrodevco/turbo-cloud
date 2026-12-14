using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>Removes the picked variable from the selected targets. Param 0 is the target type.</summary>
[RoomObjectLogic("wf_act_remove_var")]
public class WiredActionRemoveVariable(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.REMOVE_VARIABLE;

    // After Give Variable (official client capture 2026-10-25T03-40-22, LAB-W5 wlab9
    // action.39.X1b, 8/8) and, an inference, after Change Variable too.
    public override int RunOrder => (int)WiredActionType.CHANGE_VARIABLE * 10 + 2;

    protected override bool AllowsWallFurni => true;

    public override int GetMaxVariableIds() => 1;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [WiredRules.HeldVariableTarget(WiredVariableTargetType.User)];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots() =>
        AllVariablesContext();

    public override Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var variable = GetVariable(0);

        if (variable is null)
            return Task.FromResult(false);

        var targetType = GetTargetType(variable, 0);

        if (WiredRules.IsAlwaysHeld(targetType))
            return Task.FromResult(false);

        var selection = ctx.GetSelection(this);
        var id = variable.GetVarSnapshot().VariableId;
        var removed = false;

        foreach (var targetId in GetTargetIds(targetType, selection))
        {
            removed |= variable.RemoveValue(new WiredVariableKey(id, targetType, targetId));
        }

        return Task.FromResult(removed);
    }
}
