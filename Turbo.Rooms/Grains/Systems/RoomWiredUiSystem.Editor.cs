using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredUi;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// Saving a wired window. The client's editor holds the same limits; every one is checked again
/// here, each with the number of the hotel text that names it (<see cref="WiredUiSaveErrorType"/>).
/// </summary>
public sealed partial class RoomWiredUiSystem
{
    /// <summary>The caller has checked that the player may modify the room's wired.</summary>
    public async Task<WiredUiSaveErrorType> SaveAsync(
        ActionContext ctx,
        WiredUiSnapshot proposed,
        CancellationToken ct
    )
    {
        if (!TryGetFurni(proposed.FurniId, out var ui))
            return WiredUiSaveErrorType.FurniGone;

        if (proposed.Type != ui.UiType)
            return WiredUiSaveErrorType.TypeMismatch;

        var clean = proposed with
        {
            Title = OneLine(proposed.Title),
            Body = Text(proposed.Body),
            PrimaryLabel = OneLine(proposed.PrimaryLabel),
            SecondaryLabel = proposed.SecondaryLabel is { } label ? OneLine(label) : null,
            Options =
            [
                .. proposed.Options.Select(x =>
                    x with
                    {
                        // A line break is refused below rather than taken out.
                        Text = x.Text.Trim(),
                    }
                ),
            ],
        };

        if (Check(ui, clean) is var error and not WiredUiSaveErrorType.None)
            return error;

        await ui.StoreAsync(ctx, clean, ct);

        // Whoever has it open sees it as it is now. One who has another window of its new group
        // open keeps both until either closes.
        var viewers = _windowsByPlayer
            .Where(x => x.Value.Open.Contains(ui))
            .Select(x => x.Key)
            .ToList();

        if (viewers.Count > 0)
            await GrainFactory.SendComposerToPlayersAsync(
                viewers,
                new WiredUiShowMessageComposer { Ui = ui.Ui },
                ct
            );

        return WiredUiSaveErrorType.None;
    }

    private WiredUiSaveErrorType Check(FurnitureWiredUiLogic furni, WiredUiSnapshot ui)
    {
        if (ui.WindowGroup.Length > WiredUiData.WINDOW_GROUP_MAX_LENGTH)
            return WiredUiSaveErrorType.WindowGroupTooLong;

        if (!IsIdentifier(ui.WindowGroup))
            return WiredUiSaveErrorType.WindowGroupSyntax;

        if (ui.Title.Length > WiredUiData.TITLE_MAX_LENGTH)
            return WiredUiSaveErrorType.TitleTooLong;

        if (ui.Body.Length > WiredUiData.BODY_MAX_LENGTH)
            return WiredUiSaveErrorType.BodyTooLong;

        if (
            ui.PrimaryLabel.Length > WiredUiData.LABEL_MAX_LENGTH
            || ui.SecondaryLabel?.Length > WiredUiData.LABEL_MAX_LENGTH
        )
            return WiredUiSaveErrorType.ButtonLabelTooLong;

        var error = ui.Type switch
        {
            WiredUiType.Keyboard => CheckKeys(ui),
            WiredUiType.Cutscene => CheckCutscene(furni, ui),
            _ => WiredUiSaveErrorType.None,
        };

        if (error != WiredUiSaveErrorType.None)
            return error;

        IEnumerable<string> texts =
        [
            ui.Title,
            ui.Body,
            ui.PrimaryLabel,
            ui.SecondaryLabel ?? string.Empty,
            .. ui.Options.Select(x => x.Text),
        ];

        return texts.All(WordFilter.IsClean)
            ? WiredUiSaveErrorType.None
            : WiredUiSaveErrorType.TextNotAllowed;
    }

    private static WiredUiSaveErrorType CheckKeys(WiredUiSnapshot ui) =>
        ui.KeyCodes.Length > 0
        && ui.KeyCodes.All(WiredUiInputs.IsSupportedKey)
        && ui.KeyCodes.Distinct().Count() == ui.KeyCodes.Length
            ? WiredUiSaveErrorType.None
            : WiredUiSaveErrorType.InvalidKeys;

    private WiredUiSaveErrorType CheckCutscene(FurnitureWiredUiLogic furni, WiredUiSnapshot ui)
    {
        if (
            ui.WindowId.Length is 0 or > WiredUiData.WINDOW_ID_MAX_LENGTH
            || !IsIdentifier(ui.WindowId)
        )
            return WiredUiSaveErrorType.InvalidWindowId;

        if (
            Furni.Any(x =>
                x != furni && x.UiType == WiredUiType.Cutscene && x.Ui.WindowId == ui.WindowId
            )
        )
            return WiredUiSaveErrorType.WindowIdInUse;

        if (ui.Options.Length is 0 or > WiredUiData.MAX_OPTIONS)
            return WiredUiSaveErrorType.OptionCount;

        if (
            ui.Options.Any(x =>
                x.OptionId.Length > WiredUiData.OPTION_ID_MAX_LENGTH || !IsIdentifier(x.OptionId)
            )
        )
            return WiredUiSaveErrorType.InvalidOptionId;

        if (ui.Options.Select(WiredUiInputs.OptionName).Distinct().Count() != ui.Options.Length)
            return WiredUiSaveErrorType.DuplicateOptionId;

        return ui.Options.Any(x =>
            x.Text.Length is 0 or > WiredUiData.OPTION_TEXT_MAX_LENGTH || x.Text.Any(char.IsControl)
        )
            ? WiredUiSaveErrorType.InvalidOptionText
            : WiredUiSaveErrorType.None;
    }

    /// <summary>Lowercase letters, digits and underscores; an empty one is the caller's to judge.</summary>
    private static bool IsIdentifier(string text) =>
        text.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_');

    private static string OneLine(string text) =>
        new string([.. text.Where(c => !char.IsControl(c))]).Trim();

    private static string Text(string text)
    {
        var builder = new StringBuilder(text.Length);

        foreach (var c in text.ReplaceLineEndings("\n"))
        {
            if (c == '\n' || !char.IsControl(c))
                builder.Append(c);
        }

        return builder.ToString().Trim();
    }
}
