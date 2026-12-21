using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;
using Turbo.Rooms.Wired.Variables;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;

/// <summary>
/// Replaces "$(name)" in the text of the stack actions with the value of the picked variable on
/// the triggering target. Params: show every target (joined by the delimiter), the variable
/// target, and text mode, which prints the text connector label of the value instead.
/// </summary>
[RoomObjectLogic("wf_xtra_text_output_variable")]
public class WiredAddonVariablePlaceholder(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredAddonLogic(stuffDataFactory, ctx), IWiredTextPlaceholder
{
    private const char SIGIL = '$';

    public override int WiredCode => (int)WiredAddonType.VARIABLE_PLACEHOLDER;

    protected override bool AllowsWallFurni => true;

    public override int GetMaxVariableIds() => 1;

    protected override IReadOnlyList<WiredTextField> GetTextFields() => PlaceholderTextFields;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredBoolParamRule(false),
            WiredRules.VariableTarget(WiredVariableTargetType.User),
            new WiredBoolParamRule(false),
        ];

    /// <summary>
    /// The name, and the delimiter with "show all", are refused as Habbo refuses them
    /// (<see cref="WiredNameRules.PlaceholderError"/>), and so is a name another placeholder of
    /// this kind on the stack has (<see cref="WiredPlaceholderText.IsNameTakenOnStack"/>).
    /// </summary>
    public override Task<bool> ApplyWiredUpdateAsync(
        ActionContext ctx,
        UpdateWiredMessage update,
        CancellationToken ct
    ) =>
        WiredNameRules.PlaceholderError(update.StringParam, showsAll: update.IntParams is [1, ..])
            is { } error
            ? throw new WiredSaveRefusedException(error)
        : WiredPlaceholderText.IsNameTakenOnStack(
            this,
            FurniModule.GetFloorItemsOnTile(_ctx.GetTileIdx()),
            update.StringParam
        )
            ? throw new WiredSaveRefusedException(WiredSaveErrors.CAPTURE_DESTINATION_CONFLICT)
        : base.ApplyWiredUpdateAsync(ctx, update, ct);

    // Its holders come from one source, the furni or the user kind as the variable's target is
    // (AS3: mergedSelections [[0, 0]]); the triggering ones first, as it read before it had a
    // source of its own.
    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots() =>
        AllVariablesContext();

    public override Task<bool> MutatePolicyAsync(IWiredProcessingContext ctx, CancellationToken ct)
    {
        ctx.Policy.TextPlaceholders.Add(this);

        return Task.FromResult(true);
    }

    public string Token =>
        WiredPlaceholderText.SplitNameAndDelimiter(_wiredData?.StringParam).Item1
            is { Length: > 0 } name
            ? WiredPlaceholderText.Token(SIGIL, name)
            : string.Empty;

    public Task<string> ApplyAsync(IWiredExecutionContext ctx, string text, CancellationToken ct)
    {
        var (name, delimiter) = WiredPlaceholderText.SplitNameAndDelimiter(_wiredData.StringParam);
        var variable = GetVariable(0);

        if (
            variable is null
            || name.Length == 0
            || !text.Contains(WiredPlaceholderText.Token(SIGIL, name), StringComparison.Ordinal)
        )
            return Task.FromResult(text);

        var snapshot = variable.GetVarSnapshot();
        var targetType = GetTargetType(variable, 1);
        var textMode = GetIntParamOrDefault(2, false);
        var values = new List<string>();

        var holders = targetType switch
        {
            WiredVariableTargetType.User => WiredSlotSelection.ForUserSlot(this, ctx, 0),
            WiredVariableTargetType.Furni => WiredSlotSelection.ForSlot(this, ctx, 0),
            _ => ctx.Selected,
        };

        var targetIds = GetTargetIds(targetType, holders).ToList();

        // Nobody to read, a single value leaves the placeholder as written: "V=[$(v)]" (official
        // client capture 2026-10-25T09-13-22, wired matrix addon.15.R1b 2/2), as Username and
        // Furni Name do (FurnitureWiredNamePlaceholderLogic); "show all" printing nothing is
        // inferred from those.
        if (targetIds.Count == 0 && !GetIntParamOrDefault(0, false))
            return Task.FromResult(text);

        // A single value is read on one holder drawn anew each time the stack runs: over six
        // furni holding 1 to 6, clicks on one save printed 3, 6, 4, 3, 4, 1 (official client
        // capture 2026-12-14, stack lab ctx7, 30 clicks over 5 saves).
        if (targetIds.Count > 1 && !GetIntParamOrDefault(0, false))
            targetIds = [targetIds[Random.Shared.Next(targetIds.Count)]];

        foreach (var targetId in targetIds)
        {
            var key = new WiredVariableKey(snapshot.VariableId, targetType, targetId);

            if (!variable.TryGetValue(key, out var value))
            {
                // Habbo prints "null" for a holder without a value: a context variable nobody gave
                // ("C=null", official client capture 2026-10-25, wired matrix variable.3.X1 4/4,
                // addon.16.R3 2/2), a selected user who left ("V=null" in text mode, the connector
                // does not map it, addon.1000.B2 2/2), a Level Up's is_maxed (addon.1001.R1, 18/18).
                // Each such holder of a "show all" list printing "null" is inferred. A sub-variable
                // whose parent holds nothing on the target is not read there at all.
                if (variable is WiredSubVariable sub && !sub.HoldsNoValueFor(key))
                    continue;

                values.Add(WiredPlaceholderText.NO_VALUE_TEXT);

                if (!GetIntParamOrDefault(0, false))
                    break;

                continue;
            }

            values.Add(
                textMode && snapshot.TextConnectors.TryGetValue(value, out var label) ? label
                : textMode && snapshot.TextConnectorFallback is { } fallback ? fallback
                : value.Value.ToString(CultureInfo.InvariantCulture)
            );

            if (!GetIntParamOrDefault(0, false))
                break;
        }

        return Task.FromResult(
            text.Replace(
                WiredPlaceholderText.Token(SIGIL, name),
                string.Join(delimiter, values),
                StringComparison.Ordinal
            )
        );
    }
}
