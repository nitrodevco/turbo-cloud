using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredUi;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// "Open UI": opens the picked UI furni's window for the users. Its one param, "Close existing
/// window" (habbo-js 140; off in a fresh box, official client capture 2026-12-17), says what
/// happens when the user already has one of the same Window
/// Group (<see cref="Turbo.Rooms.Grains.Systems.RoomWiredUiSystem.ShowAsync"/>). The window's
/// texts take this stack's placeholders, as any text a box shows does.
/// </summary>
[RoomObjectLogic("wf_act_open_ui")]
public class WiredActionOpenUi(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.OPEN_UI;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [new WiredBoolParamRule(false) { Clamps = true }];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    protected override string? RefusePickInSlot(int slot, IRoomItem? item) =>
        item?.Logic is FurnitureWiredUiLogic ? null : WiredSaveErrors.REQUIRE_UI_FURNITURE;

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var selection = ctx.GetSelection(this);
        var players = GetPlayers(selection);

        if (players.Count == 0)
            return false;

        var closeExisting = GetIntParamOrDefault(0, false);
        var shown = false;

        foreach (
            var ui in GetFloorItems(selection).Select(x => x.Logic).OfType<FurnitureWiredUiLogic>()
        )
        {
            // The placeholders read the stack, not the user it opens for: filled in once.
            var window = await FillInAsync(ctx, ui.Ui, ct);

            foreach (var player in players)
                shown |= await WiredUiSystem.ShowAsync(player, window, closeExisting, ct);
        }

        return shown;
    }

    /// <summary>
    /// The window with its title, message, labels and choices run through the stack's
    /// placeholders, then the room's filter: what a placeholder puts in was checked by no editor.
    /// Its group, identifier and choice ids are what its inputs go by, and stay as written.
    /// </summary>
    private async Task<WiredUiSnapshot> FillInAsync(
        IWiredExecutionContext ctx,
        WiredUiSnapshot ui,
        CancellationToken ct
    )
    {
        var options = ImmutableArray.CreateBuilder<WiredUiOptionSnapshot>(ui.Options.Length);

        foreach (var option in ui.Options)
            options.Add(option with { Text = await FillInAsync(ctx, option.Text, ct) });

        return ui with
        {
            Title = await FillInAsync(ctx, ui.Title, ct),
            Body = await FillInAsync(ctx, ui.Body, ct),
            PrimaryLabel = await FillInAsync(ctx, ui.PrimaryLabel, ct),
            SecondaryLabel = ui.SecondaryLabel is { } secondary
                ? await FillInAsync(ctx, secondary, ct)
                : null,
            Options = options.MoveToImmutable(),
        };
    }

    private async Task<string> FillInAsync(
        IWiredExecutionContext ctx,
        string text,
        CancellationToken ct
    ) => ModerationModule.ApplyFilter(await ctx.FormatTextAsync(text, ct));
}
