using System;
using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;

/// <summary>
/// Variable plumbing shared by the boxes that read or write variables: resolving a picked
/// variable, the targets a target type maps to in a selection, and the "value or another
/// variable" operand block the client writes as (mode, hi, lo, operand target).
/// </summary>
public abstract partial class FurnitureWiredLogic
{
    /// <summary>The variable picked at <paramref name="index"/>, or null when unset or gone.</summary>
    protected IWiredVariable? GetVariable(int index)
    {
        if (_wiredData is null || index < 0 || index >= _wiredData.VariableIds.Count)
            return null;

        return WiredVariableId.TryParse(_wiredData.VariableIds[index], out var variableId)
            ? WiredSystem.GetVariableById(variableId)
            : null;
    }

    /// <summary>
    /// What the box acts on: the target type saved at <paramref name="paramIndex"/>, or the
    /// variable's own when the box was never saved with one.
    /// </summary>
    protected WiredVariableTargetType GetTargetType(IWiredVariable variable, int paramIndex) =>
        GetIntParamOrDefault(paramIndex, variable.GetVarSnapshot().TargetType);

    /// <summary>The editor context of a box that lets the user pick any variable in the room.</summary>
    protected List<WiredVariableContextSnapshot> AllVariablesContext() =>
        [
            new WiredVariableAllInRoomSnapshot()
            {
                ContextType = WiredContextType.AllVariablesInRoom,
                AllVariablesHash = WiredSystem.AllVariablesHash,
            },
        ];

    /// <summary>
    /// A number the client writes as two ints (<c>Util.pushIntAsLong</c>), the high word at
    /// <paramref name="hiIndex"/> and the low word after it, read whole as one 64-bit number.
    /// The box declares a plain int rule at both.
    /// </summary>
    protected long GetLongParam(int hiIndex) =>
        ToLong(GetIntParamOrDefault(hiIndex, 0), GetIntParamOrDefault(hiIndex + 1, 0));

    /// <summary>
    /// Two ints as one 64-bit number, as Habbo reads them. The editor writes the high word as the
    /// low word's sign, but Habbo took other high words and read them too (official lab replay
    /// wlab8/0: Set with 2147483647 and -1 held 2^63 - 1, Divide by 1 and 0 divided by 2^32).
    /// </summary>
    protected static long ToLong(int high, int low) => ((long)high << 32) | (uint)low;

    /// <summary>
    /// One merged selection of a variable box: its furni slot and its user slot of the same
    /// index together (AS3 <c>ChangeVariable.mergedSelections</c> <c>[[0,0],[1,1]]</c>: 0 the
    /// holders acted on, <c>variables_destination</c>; 1 the reference holders,
    /// <c>variables_reference</c>).
    /// </summary>
    protected IWiredSelectionSet GetMergedSelection(IWiredContext ctx, int slot) =>
        WiredSlotSelection
            .ForSlot(this, ctx, slot)
            .UnionWith(WiredSlotSelection.ForUserSlot(this, ctx, slot));

    /// <summary>
    /// The same for a box whose reference holders sit in a furni slot and a user slot of
    /// different indices.
    /// </summary>
    protected IWiredSelectionSet GetMergedSelection(
        IWiredContext ctx,
        int furniSlot,
        int userSlot
    ) =>
        WiredSlotSelection
            .ForSlot(this, ctx, furniSlot)
            .UnionWith(WiredSlotSelection.ForUserSlot(this, ctx, userSlot));

    /// <summary>The ids a variable of this target type is keyed by within a selection.</summary>
    protected static IEnumerable<int> GetTargetIds(
        WiredVariableTargetType targetType,
        IWiredSelectionSet selection
    ) =>
        targetType switch
        {
            WiredVariableTargetType.Furni => selection.SelectedFurniIds,
            WiredVariableTargetType.User => selection.SelectedAvatarIds.Select(x => x.Value),
            _ => [0],
        };

    /// <summary>
    /// Resolves the operand of a comparison or arithmetic box: a literal, or, when the editor's
    /// value-or-variable switch at <paramref name="modeIndex"/> is on, the operand variable read
    /// on one holder of the selection (<see cref="TryReadVariableOperand"/>). Boxes declare that
    /// switch as a <see cref="Turbo.Rooms.Wired.Rules.WiredBoolParamRule"/>.
    /// </summary>
    protected bool TryResolveOperand(
        int modeIndex,
        int hiIndex,
        int operandTargetIndex,
        int operandVariableIndex,
        IWiredSelectionSet selection,
        out long value
    )
    {
        value = 0;

        if (!GetIntParamOrDefault(modeIndex, false))
        {
            value = GetLongParam(hiIndex);

            return true;
        }

        return TryReadVariableOperand(
            operandVariableIndex,
            operandTargetIndex,
            selection,
            out value
        );
    }

    /// <summary>
    /// The variable half of a value-or-variable input: the picked variable, read on one of the
    /// selection's holders (<see cref="ReadOnOneHolder"/>). The box declares a
    /// <see cref="Turbo.Rooms.Wired.Rules.WiredRules.VariableTarget"/> rule at
    /// <paramref name="operandTargetIndex"/>.
    /// </summary>
    protected bool TryReadVariableOperand(
        int operandVariableIndex,
        int operandTargetIndex,
        IWiredSelectionSet selection,
        out long value
    )
    {
        value = 0;

        var operand = GetVariable(operandVariableIndex);

        if (operand is null)
            return false;

        if (
            ReadOnOneHolder(operand, GetTargetType(operand, operandTargetIndex), selection)
            is not { } found
        )
            return false;

        value = found;

        return true;
    }

    /// <summary>
    /// A variable read where a box wants one value of a selection that may hold several: on one
    /// of its holders, drawn anew each time; null when none holds it. Change Variable Value
    /// setting a furni to the variable of five others holding 10 to 50 read all five over 24
    /// runs, two runs of one save reading different holders, whatever the values, the order of
    /// the picks or the order the furni were given the variable; of two holders it read either
    /// (official client capture 2026-12-21, WIRED TEST, stack lab ctx24). The Variable
    /// placeholder draws its one value so too (<see cref="WiredAddonVariablePlaceholder"/>).
    /// That every other box draws alike, and that a target without the variable is never drawn,
    /// is inferred.
    /// </summary>
    protected static WiredVariableValue? ReadOnOneHolder(
        IWiredVariable variable,
        WiredVariableTargetType targetType,
        IWiredSelectionSet selection
    )
    {
        WiredVariableValue? drawn = null;
        var holders = 0;

        // One pass, each holder kept with a chance of one in how many have been seen: every
        // holder ends up the one read equally often.
        foreach (var targetId in GetTargetIds(targetType, selection))
        {
            if (ReadVariable(variable, targetType, targetId) is not { } found)
                continue;

            holders++;

            if (Random.Shared.Next(holders) == 0)
                drawn = found;
        }

        return drawn;
    }

    /// <summary>
    /// The "same holder" half of a value-or-variable input (WIN63-202610121624
    /// <c>ValueOrVariableSection</c>, <c>wiredfurni.params.variables.reference_value.same_holder</c>):
    /// the operand variable read on the very furni or user being acted on, so "increase @altitude
    /// with @height" on a group of furni gives each its own height (Wired Faculty, 12/10/2026).
    /// False when that holder does not hold it. The editor only offers it when the reference
    /// targets the same kind as the subject, so the subject's target type is used. Every caller
    /// asks it per holder in a loop, so it takes the operand variable found once before the loop
    /// (<see cref="GetVariable"/> parses the id and looks it up), never the index to find it by.
    /// </summary>
    protected static bool TryReadOperandOnHolder(
        IWiredVariable? operand,
        WiredVariableTargetType targetType,
        int targetId,
        out long value
    )
    {
        value = 0;

        if (operand is null || ReadVariable(operand, targetType, targetId) is not { } found)
            return false;

        value = found;

        return true;
    }

    /// <summary>Reads a variable on one target, null when the target has no value.</summary>
    protected static WiredVariableValue? ReadVariable(
        IWiredVariable variable,
        WiredVariableTargetType targetType,
        int targetId
    )
    {
        var key = new WiredVariableKey(variable.GetVarSnapshot().VariableId, targetType, targetId);

        return variable.TryGetValue(key, out var value) ? value : null;
    }
}
