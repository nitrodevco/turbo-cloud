using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredUi;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;

/// <summary>
/// "UI Input received": a user pressed one of up to ten inputs in the window of a picked UI
/// furni. The inputs are its text, <c>&lt;window&gt;.&lt;input&gt;</c> each, separated by tabs
/// (habbo-js 140), picked from the ones the room's UI furni have.
/// </summary>
[RoomObjectLogic("wf_trg_ui_input")]
public class WiredTriggerUiInput(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredFurniEventTriggerLogic<PlayerWiredUiInputEvent>(stuffDataFactory, ctx)
{
    // wired.ui.input.invalid_selection: "Choose a different input in each row, up to 10 inputs."
    private const int MAX_INPUTS = 10;

    // "cutscene.", an identifier of 40, a dot and a choice's id of 40 is the longest of them.
    private const int INPUT_MAX_LENGTH = 90;

    public override int WiredCode => (int)WiredTriggerType.UI_INPUT;

    /// <summary>The inputs the box waits for, for the clients to know which to wait an answer for.</summary>
    public IReadOnlyList<string> InputPaths =>
        GetStringParam().Split(WiredTextField.SEPARATOR, StringSplitOptions.RemoveEmptyEntries);

    protected override RoomObjectId GetFurniId(PlayerWiredUiInputEvent evt) => evt.FurniId;

    // The window outlives its furni, and the box fires for it (official client capture 2026-12-17).
    protected override bool FiresForFurniGone => true;

    protected override string? RefusePickInSlot(int slot, IRoomItem? item) =>
        item?.Logic is FurnitureWiredUiLogic ? null : WiredSaveErrors.REQUIRE_UI_FURNITURE;

    protected override IReadOnlyList<WiredTextField> GetTextFields() =>
        [.. Enumerable.Repeat(new WiredTextField(INPUT_MAX_LENGTH), MAX_INPUTS)];

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots() =>
        [
            new WiredUiInputsContextSnapshot
            {
                ContextType = WiredContextType.UiInputs,
                InputPaths =
                [
                    .. WiredUiSystem
                        .Furni.SelectMany(x => WiredUiInputs.PathsOf(x.Ui))
                        .Distinct(StringComparer.Ordinal)
                        .Order(StringComparer.Ordinal),
                ],
            },
        ];

    // The room's UI furni come, go and are saved without this box hearing of it.
    public override Task<bool> RefreshEditorContextAsync(CancellationToken ct) =>
        Task.FromResult(true);

    public override Task<bool> ApplyWiredUpdateAsync(
        ActionContext ctx,
        UpdateWiredMessage update,
        CancellationToken ct
    )
    {
        var paths = (update.StringParam ?? string.Empty).Split(
            WiredTextField.SEPARATOR,
            StringSplitOptions.RemoveEmptyEntries
        );

        // An input the box already waits for may stay although its window has left the room
        // (inference: the editor keeps showing it), so that the rest can still be edited.
        var known = WiredUiSystem
            .Furni.SelectMany(x => WiredUiInputs.PathsOf(x.Ui))
            .Concat(InputPaths)
            .ToHashSet(StringComparer.Ordinal);

        // No input at all and the same one twice are the editor's to refuse: the hotel saves both
        // (official client capture 2026-12-17).
        if (paths.Length > MAX_INPUTS || !paths.All(known.Contains))
            throw new WiredSaveRefusedException(WiredSaveErrors.UI_INPUTS_INVALID);

        return base.ApplyWiredUpdateAsync(ctx, update, ct);
    }

    public override async Task<bool> MatchesEventAsync(RoomEvent evt, CancellationToken ct) =>
        evt is PlayerWiredUiInputEvent input
        && InputPaths.Contains(input.InputPath, StringComparer.Ordinal)
        && await base.MatchesEventAsync(evt, ct);
}
