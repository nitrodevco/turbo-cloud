using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;

/// <summary>
/// A placeholder addon that puts names into the text of the stack's actions: "$(name)" becomes
/// the name of one selected user or furni, or, with param 0 set, of all of them joined by
/// the delimiter after the tab in the string param. The one is drawn anew each time the stack
/// runs: over a Habbo and a bot, twelve clicks on one save printed each name six times (official
/// client capture 2026-12-14, stack lab ctx8; Furni Name doing the same is inferred). Which names is the subclass's, read from the
/// add-on's own source: two placeholders on one stack may name the triggering user and the
/// selector's (Wired Faculty, "How to make bot say the name of both the Triggering and the
/// Target user", 24/05/2025).
/// </summary>
public abstract class FurnitureWiredNamePlaceholderLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredAddonLogic(stuffDataFactory, ctx), IWiredTextPlaceholder
{
    private const char SIGIL = '$';

    public override List<IWiredParamRule> GetIntParamRules() => [new WiredBoolParamRule(false)];

    protected override IReadOnlyList<WiredTextField> GetTextFields() => PlaceholderTextFields;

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

    /// <summary>The names of what the add-on's source selects.</summary>
    protected abstract List<string> GetNames(IWiredExecutionContext ctx);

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

        if (
            name.Length == 0
            || !text.Contains(WiredPlaceholderText.Token(SIGIL, name), StringComparison.Ordinal)
        )
            return Task.FromResult(text);

        var names = GetNames(ctx);
        var showsAll = GetIntParamOrDefault(0, false);

        // With nothing to name, "show all" prints nothing and a single name leaves the
        // placeholder as written: "W= end" and "W=$(fw) end" (official client capture 2026-10-24,
        // W3 lab addon.19.B4, Furni Name with no furni, 2/2 each); Username over an empty user
        // selection the same, "$(u)" kept 2/2 and "" 1/1 (2026-10-25T01-11, addon.14.X6).
        if (names.Count == 0 && !showsAll)
            return Task.FromResult(text);

        var replacement =
            names.Count == 0 ? string.Empty
            : showsAll ? string.Join(delimiter, names)
            : names[Random.Shared.Next(names.Count)];

        return Task.FromResult(
            text.Replace(
                WiredPlaceholderText.Token(SIGIL, name),
                replacement,
                StringComparison.Ordinal
            )
        );
    }
}
