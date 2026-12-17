using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredUi;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The wired windows of client build 140: the editor's contents are checked by the room, and a
/// press counts only for a window the room opened for that user.
/// </summary>
public sealed class WiredUiFurniTests
{
    private const int USER = 5;
    private const int DIALOG = 30;
    private const int KEYBOARD = 31;
    private const int CUTSCENE = 32;

    private readonly WiredRoom _room = new(8, 8);
    private readonly FurnitureWiredUiLogic _dialog;
    private readonly FurnitureWiredUiLogic _keyboard;
    private readonly FurnitureWiredUiLogic _cutscene;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredUiSystem Ui => _room.Harness.Room.WiredUiSystem;

    public WiredUiFurniTests()
    {
        _room.Enter(USER, 1, 1);
        _dialog = _room.AddBox<FurnitureWiredUiConfirmationLogic>(
            DIALOG,
            3,
            3,
            "wf_ui_confirmation"
        );
        _keyboard = _room.AddBox<FurnitureWiredUiKeyboardLogic>(KEYBOARD, 4, 3, "wf_ui_keyboard");
        _cutscene = _room.AddBox<FurnitureWiredUiCutsceneLogic>(
            CUTSCENE,
            5,
            3,
            "wf_ui_cutscene_options"
        );
    }

    [Fact]
    public async Task A_button_is_taken_once_and_closes_the_dialog()
    {
        (await OpenAsync(_dialog)).Should().BeTrue();

        await PressAsync(DIALOG, "primary");
        await PressAsync(DIALOG, "primary");

        Results().Should().Equal(WiredUiInputResultType.Accepted, WiredUiInputResultType.Refused);
        Ui.IsOpen(_room.Avatars[USER].PlayerId, _dialog, sameGroup: false).Should().BeFalse();
        Sent<WiredUiHideMessageComposer>().Should().ContainSingle();
    }

    [Fact]
    public async Task A_press_in_a_window_that_is_not_open_is_refused()
    {
        await PressAsync(DIALOG, "primary");
        await OpenAsync(_dialog);
        await PressAsync(DIALOG, "no_such_button");

        Results().Should().Equal(WiredUiInputResultType.Refused, WiredUiInputResultType.Refused);
    }

    [Fact]
    public async Task A_window_group_shows_one_window()
    {
        await SaveAsync(_dialog.Ui with { WindowGroup = "menu" });
        await SaveAsync(_keyboard.Ui with { WindowGroup = "menu" });
        var player = _room.Avatars[USER];
        await OpenAsync(_dialog);

        (await Ui.ShowAsync(player, _keyboard, closeExisting: false, Ct)).Should().BeFalse();
        (await Ui.ShowAsync(player, _keyboard, closeExisting: true, Ct)).Should().BeTrue();

        Ui.IsOpen(player.PlayerId, _dialog, sameGroup: false).Should().BeFalse();
        Ui.IsOpen(player.PlayerId, _dialog, sameGroup: true).Should().BeTrue();
    }

    [Fact]
    public async Task Presses_past_the_limit_are_answered_and_dropped()
    {
        await OpenAsync(_keyboard);

        for (var i = 0; i < 21; i++)
            await PressAsync(KEYBOARD, "key_space");

        Results().Count(x => x == WiredUiInputResultType.Accepted).Should().Be(20);
        Results()[^1].Should().Be(WiredUiInputResultType.Ignored);
    }

    [Fact]
    public async Task The_editor_refuses_what_it_could_not_have_written()
    {
        (await SaveAsync(_dialog.Ui with { WindowGroup = new string('a', 65) }))
            .Should()
            .Be(WiredUiSaveErrorType.WindowGroupTooLong);
        (await SaveAsync(_dialog.Ui with { WindowGroup = "No Good" }))
            .Should()
            .Be(WiredUiSaveErrorType.WindowGroupSyntax);
        (await SaveAsync(_dialog.Ui with { Type = WiredUiType.Warning }))
            .Should()
            .Be(WiredUiSaveErrorType.TypeMismatch);
        (await SaveAsync(_dialog.Ui with { FurniId = 999 }))
            .Should()
            .Be(WiredUiSaveErrorType.FurniGone);
        (await SaveAsync(_keyboard.Ui with { KeyCodes = [] }))
            .Should()
            .Be(WiredUiSaveErrorType.InvalidKeys);
    }

    [Fact]
    public async Task A_cutscene_shows_nothing_until_it_has_choices()
    {
        (await OpenAsync(_cutscene)).Should().BeFalse();

        (
            await SaveAsync(
                _cutscene.Ui with
                {
                    WindowId = "door",
                    Options = [new WiredUiOptionSnapshot { OptionId = "open", Text = "Open it" }],
                }
            )
        )
            .Should()
            .Be(WiredUiSaveErrorType.None);
        (await OpenAsync(_cutscene)).Should().BeTrue();
        Sent<WiredUiShowMessageComposer>()
            .Should()
            .ContainSingle()
            .Which.Ui.Options.Should()
            .ContainSingle()
            .Which.Text.Should()
            .Be("Open it");
    }

    [Fact]
    public async Task A_furni_that_leaves_the_room_closes_its_window()
    {
        await OpenAsync(_dialog);

        await Ui.CloseForEveryoneAsync(DIALOG, Ct);

        Sent<WiredUiHideMessageComposer>().Should().ContainSingle();
        Ui.IsOpen(_room.Avatars[USER].PlayerId, _dialog, sameGroup: false).Should().BeFalse();
    }

    private Task<bool> OpenAsync(FurnitureWiredUiLogic ui) =>
        Ui.ShowAsync(_room.Avatars[USER], ui, closeExisting: true, Ct);

    private Task PressAsync(int furniId, string input) =>
        Ui.OnInputAsync(_room.ContextFor(USER), furniId, 1, input, string.Empty, Ct);

    private Task<WiredUiSaveErrorType> SaveAsync(WiredUiSnapshot ui) =>
        Ui.SaveAsync(_room.ContextFor(USER), ui, Ct);

    private List<WiredUiInputResultType> Results() =>
        [.. Sent<WiredUiInputResultMessageComposer>().Select(x => x.Result)];

    private IReadOnlyList<T> Sent<T>()
        where T : Turbo.Primitives.Networking.IComposer =>
        [.. _room.Harness.Fakes.SentToPlayer<T>(100 + USER)];
}
