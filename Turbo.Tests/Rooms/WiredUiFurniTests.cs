using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredUi;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The wired windows of client build 140: the editor's contents are checked by the room, and a
/// press counts only for a window the room opened for that user. What opens, closes and is answered,
/// and in what order, is what the hotel sent (official client capture 2026-12-17,
/// WIN63-202612171457).
/// </summary>
public sealed class WiredUiFurniTests
{
    private const int USER = 5;
    private const int DIALOG = 30;
    private const int KEYBOARD = 31;
    private const int CUTSCENE = 32;

    private const int TRIGGER = 40;
    private const int CONDITION = 41;
    private const int ADDON = 42;

    private readonly WiredStacks _stacks = new();
    private readonly WiredRoom _room;
    private readonly FurnitureWiredUiLogic _dialog;
    private readonly FurnitureWiredUiLogic _keyboard;
    private readonly FurnitureWiredUiLogic _cutscene;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredUiSystem Ui => _room.Harness.Room.WiredUiSystem;

    public WiredUiFurniTests()
    {
        _room = _stacks.Room;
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

        (await Ui.ShowAsync(player, _keyboard.Ui, closeExisting: false, Ct)).Should().BeFalse();
        (await Ui.ShowAsync(player, _keyboard.Ui, closeExisting: true, Ct)).Should().BeTrue();

        Ui.IsOpen(player.PlayerId, _dialog, sameGroup: false).Should().BeFalse();
        Ui.IsOpen(player.PlayerId, _dialog, sameGroup: true).Should().BeTrue();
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
        // "W" stands for the up arrow while it is bound, so this keyboard has nothing to press.
        (await SaveAsync(_keyboard.Ui with { KeyCodes = [87], BindWasdToArrows = true }))
            .Should()
            .Be(WiredUiSaveErrorType.InvalidKeys);
    }

    [Fact]
    public async Task What_is_written_in_a_window_is_kept_as_it_was_written()
    {
        const string BODY = "  first\r\nsecond\tthird  ";

        (await SaveAsync(_dialog.Ui with { Title = " Title ", Body = BODY, PrimaryLabel = " Go " }))
            .Should()
            .Be(WiredUiSaveErrorType.None);

        _dialog
            .Ui.Should()
            .BeEquivalentTo(
                new
                {
                    Title = " Title ",
                    Body = BODY,
                    PrimaryLabel = " Go ",
                }
            );
    }

    [Fact]
    public async Task A_bound_letter_is_no_input_of_its_own()
    {
        await SaveAsync(_keyboard.Ui with { KeyCodes = [38, 87], BindWasdToArrows = true });
        await OpenAsync(_keyboard);

        await PressAsync(KEYBOARD, "key_w");
        await PressAsync(KEYBOARD, "key_up");
        await _stacks.TickAsync();

        _keyboard.Ui.KeyCodes.Should().Equal(38, 87);
        Results().Should().Equal(WiredUiInputResultType.Refused, WiredUiInputResultType.Accepted);
    }

    // Official client capture 2026-12-21: Habbo's fresh cutscene held one choice with no id and no
    // text, and Open UI on it sent nothing.
    [Fact]
    public async Task A_fresh_cutscene_has_one_blank_choice_and_shows_nothing_until_it_is_saved()
    {
        _cutscene
            .Ui.Options.Should()
            .Equal(new WiredUiOptionSnapshot { OptionId = string.Empty, Text = string.Empty });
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

    // Official client capture 2026-12-21: "  Shut it  " came back with its spaces; a choice of
    // spaces alone, or with a line break, was refused (28).
    [Theory]
    [InlineData("  Shut it  ", WiredUiSaveErrorType.None)]
    [InlineData("   ", WiredUiSaveErrorType.InvalidOptionText)]
    [InlineData("a\nb", WiredUiSaveErrorType.InvalidOptionText)]
    public async Task A_choice_is_kept_as_it_was_written_and_a_blank_one_is_refused(
        string text,
        WiredUiSaveErrorType expected
    )
    {
        (
            await SaveAsync(
                _cutscene.Ui with
                {
                    WindowId = "door",
                    Options = [new WiredUiOptionSnapshot { OptionId = "shut", Text = text }],
                }
            )
        )
            .Should()
            .Be(expected);

        if (expected == WiredUiSaveErrorType.None)
            _cutscene.Ui.Options.Should().ContainSingle().Which.Text.Should().Be(text);
    }

    // A Variable Placeholder "$(id)" of @user_id on the stack: Habbo's window showed the user's id
    // in its message, ours "$(id)" (official client, 2026-12-17).
    [Fact]
    public async Task A_window_shows_its_texts_with_the_stacks_placeholders_filled_in()
    {
        _room.Avatars[USER].UseName("Alice");
        await SaveAsync(
            _dialog.Ui with
            {
                Title = "Hey $(u)",
                Body = "$(u) is here",
                PrimaryLabel = "Yes $(u)",
                SecondaryLabel = "No $(u)",
            }
        );
        await SaveAsync(
            _cutscene.Ui with
            {
                WindowId = "door",
                Options = [new WiredUiOptionSnapshot { OptionId = "open", Text = "Open, $(u)" }],
            }
        );
        await _stacks.AddTriggerAsync(6, 6);
        _room.AddBox<WiredAddonUsernamePlaceholder>(ADDON, 6, 6, "wf_xtra_text_output_username");
        (await _room.SaveAsync<UpdateAddonMessage>(ADDON, [0], stringParam: "u")).Should().BeTrue();
        await _stacks.AddActionAsync<WiredActionOpenUi>(
            6,
            6,
            "wf_act_open_ui",
            [0],
            stuffIds: [DIALOG, CUTSCENE]
        );

        await _stacks.FireAsync(USER);

        var shown = Sent<WiredUiShowMessageComposer>().Select(x => x.Ui).ToList();
        shown
            .Single(x => x.FurniId == DIALOG)
            .Should()
            .BeEquivalentTo(
                new
                {
                    Title = "Hey Alice",
                    Body = "Alice is here",
                    PrimaryLabel = "Yes Alice",
                    SecondaryLabel = "No Alice",
                }
            );
        var choice = shown.Single(x => x.FurniId == CUTSCENE).Options.Should().ContainSingle();
        choice.Which.Text.Should().Be("Open, Alice");
        choice.Which.OptionId.Should().Be("open");
        _dialog.Ui.Body.Should().Be("$(u) is here", "the furni keeps what was written");

        await PressAsync(CUTSCENE, "open");
        Results().Should().Equal(WiredUiInputResultType.Accepted);
    }

    [Fact]
    public async Task A_refused_press_is_answered_with_its_input_and_no_value()
    {
        await OpenAsync(_dialog);

        await Ui.OnInputAsync(_room.ContextFor(USER), DIALOG, 9, "primary", "text", Ct);

        Sent<WiredUiInputResultMessageComposer>()
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(
                new
                {
                    FurniId = (RoomObjectId)DIALOG,
                    RequestId = 9,
                    Input = "primary",
                    Value = string.Empty,
                }
            );
        // The client reads the number: 0 is taken, the hotel refuses with 2.
        ((int)Results()[0]).Should().Be(2);
        IsOpen(_dialog).Should().BeTrue();
    }

    [Fact]
    public async Task Presses_past_the_limit_are_dropped_without_an_answer_until_one_comes_free()
    {
        var config = new WiredConfig();
        await OpenAsync(_keyboard);

        for (var i = 0; i < config.UiInputBurst + 5; i++)
            await PressAsync(KEYBOARD, "key_space");

        Results()
            .Should()
            .Equal(Enumerable.Repeat(WiredUiInputResultType.Accepted, config.UiInputBurst));

        _room.Harness.Clock.AdvanceMs(config.UiInputRefillMs);
        await PressAsync(KEYBOARD, "key_space");
        await PressAsync(KEYBOARD, "key_space");

        Results().Should().HaveCount(config.UiInputBurst + 1);
    }

    [Fact]
    public async Task Opening_an_open_window_again_closes_it_first()
    {
        var closed = await AddGivingTriggerAsync<WiredTriggerUiClosed>("wf_trg_ui_closed", DIALOG);
        await OpenAsync(_dialog);

        (await OpenAsync(_dialog, closeExisting: false)).Should().BeFalse();
        Sent<WiredUiHideMessageComposer>().Should().BeEmpty();

        (await OpenAsync(_dialog, closeExisting: true)).Should().BeTrue();
        await _stacks.TickAsync();

        Windows().Should().Equal("show", "hide", "show");
        IsOpen(_dialog).Should().BeTrue();
        _stacks.ValueOf(closed, USER).Should().Be(7);
    }

    [Fact]
    public async Task The_room_does_not_wait_for_a_window_to_open_close_or_be_answered()
    {
        var closed = await AddGivingTriggerAsync<WiredTriggerUiClosed>("wf_trg_ui_closed", DIALOG);

        await _room.Harness.Fakes.WithoutAnswersToSendsAsync(async () =>
        {
            await OpenAsync(_dialog);
            await OpenAsync(_dialog, closeExisting: true);
            await PressAsync(DIALOG, "primary");
            await _stacks.TickAsync();
        });

        Windows().Should().Equal("show", "hide", "show", "hide");
        Results().Should().Equal(WiredUiInputResultType.Accepted);
        _stacks.ValueOf(closed, USER).Should().Be(7);
    }

    [Fact]
    public async Task An_open_window_stays_as_it_was_opened()
    {
        await SaveAsync(_keyboard.Ui with { KeyCodes = [69] });
        await OpenAsync(_keyboard);

        await SaveAsync(_keyboard.Ui with { KeyCodes = [81] });
        await PressAsync(KEYBOARD, "key_q");
        await PressAsync(KEYBOARD, "key_e");
        await _stacks.TickAsync();

        Windows().Should().Equal("show");
        Results().Should().Equal(WiredUiInputResultType.Refused, WiredUiInputResultType.Accepted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_window_whose_furni_is_picked_up_can_still_be_answered(bool onInput)
    {
        var fired = onInput
            ? await AddGivingTriggerAsync<WiredTriggerUiInput>(
                "wf_trg_ui_input",
                DIALOG,
                "confirmation.primary"
            )
            : await AddGivingTriggerAsync<WiredTriggerUiClosed>("wf_trg_ui_closed", DIALOG);
        await OpenAsync(_dialog);

        _room.Harness.State.ItemsById.Remove(DIALOG);
        await _dialog.OnDetachAsync(Ct);

        Windows().Should().Equal("show");
        await PressAsync(DIALOG, "primary");
        await _stacks.TickAsync();

        Results().Should().Equal(WiredUiInputResultType.Accepted);
        Windows().Should().Equal("show", "hide");
        _stacks.ValueOf(fired, USER).Should().Be(7);
    }

    [Fact]
    public async Task The_stacks_of_a_press_run_before_its_window_closes()
    {
        var pressed = await AddGivingTriggerAsync<WiredTriggerUiInput>(
            "wf_trg_ui_input",
            DIALOG,
            "confirmation.primary"
        );
        await AddConditionAsync<WiredConditionUiIsOpen>("wf_cnd_ui_is_open", [DIALOG], any: false);
        await OpenAsync(_dialog);

        await PressAsync(DIALOG, "primary");
        await PressAsync(DIALOG, "secondary");

        // The first press waits for its stacks, and a dialog is answered once.
        Windows().Should().Equal("show");
        Results().Should().Equal(WiredUiInputResultType.Refused);

        await _stacks.TickAsync();

        _stacks.ValueOf(pressed, USER).Should().Be(7);
        Windows().Should().Equal("show", "hide");
        Results().Should().Equal(WiredUiInputResultType.Refused, WiredUiInputResultType.Accepted);
        IsOpen(_dialog).Should().BeFalse();
    }

    [Fact]
    public async Task A_window_its_own_press_opens_anew_stays()
    {
        await AddTriggerAsync<WiredTriggerUiInput>(
            "wf_trg_ui_input",
            DIALOG,
            "confirmation.primary"
        );
        await _stacks.AddActionAsync<WiredActionOpenUi>(
            6,
            6,
            "wf_act_open_ui",
            [1],
            stuffIds: [DIALOG]
        );
        await OpenAsync(_dialog);

        await PressAsync(DIALOG, "primary");
        await _stacks.TickAsync();

        Windows().Should().Equal("show", "hide", "show");
        Results().Should().Equal(WiredUiInputResultType.Refused);
        IsOpen(_dialog).Should().BeTrue();
    }

    [Fact]
    public async Task A_press_still_closes_its_window_while_the_rooms_wired_is_halted()
    {
        var wallMs = 0L;
        _room.Harness.Room.UseWiredConfig(
            new WiredConfig { KillExecutionMs = 50, RecursionTimeoutMs = 0 }
        );
        _stacks.Wired.UseWallClock(() => wallMs += 100);
        await AddTriggerAsync<WiredTriggerUiInput>(
            "wf_trg_ui_input",
            DIALOG,
            "confirmation.primary"
        );
        await _stacks.AddTriggerAsync(0, 0);
        await _stacks.FireAsync(USER);
        _stacks.ErrorCount("KILLED").Should().Be(1);
        await OpenAsync(_dialog);

        await PressAsync(DIALOG, "primary");
        Results().Should().BeEmpty("the press waits for its stacks");
        await _stacks.TickAsync();

        Results().Should().Equal(WiredUiInputResultType.Accepted);
        Windows().Should().Equal("show", "hide");
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, 7)]
    public async Task Is_open_asks_for_all_of_the_picked_windows_or_for_any(bool any, int? given)
    {
        await _stacks.AddTriggerAsync(6, 6);
        var fired = await AddGivingActionAsync();
        await AddConditionAsync<WiredConditionUiIsOpen>(
            "wf_cnd_ui_is_open",
            [DIALOG, KEYBOARD],
            any
        );
        await OpenAsync(_dialog);

        await _stacks.FireAsync(USER);

        _stacks.ValueOf(fired, USER).Should().Be(given);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("confirmation.primary\tconfirmation.primary", null)]
    [InlineData("confirmation.primary\tno.such", "wiredfurni.error.ui.inputs_invalid")]
    [InlineData(
        "confirmation.close\tconfirmation.close\tconfirmation.close\tconfirmation.close\t"
            + "confirmation.close\tconfirmation.close\tconfirmation.close\tconfirmation.close\t"
            + "confirmation.close\tconfirmation.close\tconfirmation.close",
        "wiredfurni.error.ui.inputs_invalid"
    )]
    public async Task The_inputs_a_box_waits_for_are_up_to_ten_the_room_has(
        string inputs,
        string? error
    )
    {
        _room.AddBox<WiredTriggerUiInput>(TRIGGER, 6, 6, "wf_trg_ui_input");

        (
            await _room.SaveWithResultAsync<UpdateTriggerMessage>(
                TRIGGER,
                stuffIds: [DIALOG],
                stringParam: inputs
            )
        )
            .ErrorKey.Should()
            .Be(error);
    }

    private async Task<WiredVariableUser> AddGivingTriggerAsync<T>(
        string logic,
        int picked,
        string inputs = ""
    )
        where T : class, IRoomObjectLogic
    {
        await AddTriggerAsync<T>(logic, picked, inputs);

        return await AddGivingActionAsync();
    }

    private async Task AddTriggerAsync<T>(string logic, int picked, string inputs)
        where T : class, IRoomObjectLogic
    {
        _room.AddBox<T>(TRIGGER, 6, 6, logic);
        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                TRIGGER,
                stuffIds: [picked],
                stringParam: inputs
            )
        )
            .Should()
            .BeTrue();
        await _stacks.BuildAsync(6, 6);
    }

    /// <summary>An effect on the stack that gives the user a variable with 7 in it.</summary>
    private async Task<WiredVariableUser> AddGivingActionAsync()
    {
        var variable = await _stacks.AddUserVariableAsync("given");

        await _stacks.AddActionAsync<WiredActionGiveVariable>(
            6,
            6,
            "wf_act_give_var",
            [(int)WiredVariableTargetType.User, 0, 7, 0],
            variableIds: [variable.GetVarSnapshot().VariableId.ToString()]
        );

        return variable;
    }

    private async Task AddConditionAsync<T>(string logic, int[] picked, bool any)
        where T : class, IRoomObjectLogic
    {
        _room.AddBox<T>(CONDITION, 6, 6, logic);
        (
            await _room.SaveAsync<UpdateConditionMessage>(
                CONDITION,
                [0],
                stuffIds: picked,
                definitionSpecifics: [any ? 1 : 0]
            )
        )
            .Should()
            .BeTrue();
        await _stacks.BuildAsync(6, 6);
    }

    private bool IsOpen(FurnitureWiredUiLogic ui) =>
        Ui.IsOpen(_room.Avatars[USER].PlayerId, ui, sameGroup: false);

    private Task<bool> OpenAsync(FurnitureWiredUiLogic ui, bool closeExisting = false) =>
        Ui.ShowAsync(_room.Avatars[USER], ui.Ui, closeExisting, Ct);

    private Task PressAsync(int furniId, string input) =>
        Ui.OnInputAsync(_room.ContextFor(USER), furniId, 1, input, string.Empty, Ct);

    private Task<WiredUiSaveErrorType> SaveAsync(WiredUiSnapshot ui) =>
        Ui.SaveAsync(_room.ContextFor(USER), ui, Ct);

    private List<WiredUiInputResultType> Results() =>
        [.. Sent<WiredUiInputResultMessageComposer>().Select(x => x.Result)];

    /// <summary>The windows opened and closed for the user, in order.</summary>
    private List<string> Windows() =>
        [
            .. Sent<IComposer>()
                .Select(x =>
                    x switch
                    {
                        WiredUiShowMessageComposer => "show",
                        WiredUiHideMessageComposer => "hide",
                        _ => string.Empty,
                    }
                )
                .Where(x => x.Length > 0),
        ];

    private IReadOnlyList<T> Sent<T>()
        where T : IComposer => [.. _room.Harness.Fakes.SentToPlayer<T>(100 + USER)];
}
