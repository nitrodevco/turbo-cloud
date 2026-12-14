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

/// <summary>
/// Applies an operation to the picked variable on the selected targets. Params: destination
/// target, operation, operand mode, operand (hi, lo), operand target, and since
/// WIN63-202610121624 "same holder" (AS3 <c>ChangeVariable.readIntParamsFromForm</c>: 1 when the
/// operand is a variable read on each target itself). The operand comes from a literal or a
/// second variable; a few operations take none.
/// </summary>
[RoomObjectLogic("wf_act_change_var_val")]
public class WiredActionChangeVariable(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.CHANGE_VARIABLE;

    protected override bool AllowsWallFurni => true;

    public override int GetMaxVariableIds() => 2;

    // The variable and its reference by position: the same variable may be both (official client
    // capture: Change Variable saved with ids [mark, mark]).
    protected override bool HasPositionalVariableIds => true;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            WiredRules.VariableTarget(WiredVariableTargetType.User),
            new WiredEnumParamRule<WiredVariableOperationType>(WiredVariableOperationType.Set),
            new WiredBoolParamRule(false),
            // The operand's high word: Habbo takes any, not only the 0 or -1 its editor writes
            // (official lab replay wlab8/0 saved 2147483647, 1, -2147483648 and 1073741824).
            WiredRules.AnyInt(),
            WiredRules.AnyInt(),
            // A fresh box's reference is a global variable (official client capture,
            // WIN63-202610121709: open payload defaults with -10 here).
            WiredRules.VariableTarget(WiredVariableTargetType.Global),
            new WiredBoolParamRule(false),
        ];

    private const int PARAM_SAME_HOLDER = 6;

    protected override int GetRequiredIntParamCount() => PARAM_SAME_HOLDER;

    // Two merged selections, the holders acted on and the reference holders, each its own furni
    // and user slot (official client capture of the box's sources).
    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() =>
        [
            WiredSources.FurniOrSecondary.DefaultingTo(WiredFurniSourceType.TriggeredItem),
            WiredSources.FurniOrSecondary.DefaultingTo(WiredFurniSourceType.SelectorItems),
        ];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() =>
        [WiredSources.Users, WiredSources.Users.DefaultingTo(WiredPlayerSourceType.SelectorUsers)];

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots() =>
        AllVariablesContext();

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var variable = GetVariable(0);

        // Only a variable whose value may be written, as the editor's picker offers (habbo-js
        // actiontypes/ObfDefaultActionType_d2J.js filter canWriteValue) and the variable menu's
        // Set requires. Habbo leaves a variable made without a value alone (official lab replay
        // wlab6/4).
        if (
            variable is null
            || !variable.GetVarSnapshot().Flags.Has(WiredVariableFlags.CanWriteValue)
        )
            return false;

        var selection = GetMergedSelection(ctx, 0);
        var operation = GetIntParamOrDefault(1, WiredVariableOperationType.Set);
        long operand = 0;
        var sameHolder =
            RequiresOperand(operation)
            && GetIntParamOrDefault(2, false)
            && GetIntParamOrDefault(PARAM_SAME_HOLDER, false);

        if (
            RequiresOperand(operation)
            && !sameHolder
            && !TryResolveOperand(2, 3, 5, 1, GetMergedSelection(ctx, 1), out operand)
        )
            return false;

        var targetType = GetTargetType(variable, 0);
        var changed = false;
        var batch = (ctx as WiredExecutionContext)?.VariableChanges;
        var variableId = variable.GetVarSnapshot().VariableId;
        var holderOperand = sameHolder ? GetVariable(1) : null;

        foreach (var targetId in GetTargetIds(targetType, selection))
        {
            var key = new WiredVariableKey(variableId, targetType, targetId);

            if (!variable.TryGetValue(key, out var current))
                continue;

            if (
                sameHolder
                && !TryReadOperandOnHolder(holderOperand, targetType, targetId, out operand)
            )
                continue;

            if (batch is not null)
            {
                // Held back: the stack's changes to this holder become one (WiredVariableChangeBatch).
                batch.Add(variable, key, operation, operand);
                changed = true;

                continue;
            }

            var next = WiredVariableOperations.Apply(operation, current, operand);

            // Written even when it stays the same: "Variable Changed" can react to "unchanged".
            changed |= await variable.SetValueAsync(ctx, key, new WiredVariableValue(next));
        }

        return changed;
    }

    private static bool RequiresOperand(WiredVariableOperationType operation) =>
        operation
            is not (
                WiredVariableOperationType.Absolute
                or WiredVariableOperationType.Invert
                or WiredVariableOperationType.BitCount
            );
}
