using FluentAssertions;
using Turbo.Commands;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The camera effects of client build 140: the client plays them and drops most of them while it
/// has no control, so the room has to know who has, refuse what the control box does not leave
/// its user, and believe a speech card's end only when that card can have ended so.
/// </summary>
public sealed class WiredCinematicTests
{
    private const int USER = 5;
    private const int OTHER = 6;

    private static readonly int[] CONTROL = [0, 0, 0, 200, 800, 0, 0, 0, 0, 0];

    private readonly WiredStacks _stacks = new();

    private long _avatarNow;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredCinematicSystem Cinematic => _stacks.Room.Harness.Room.CinematicSystem;

    public WiredCinematicTests()
    {
        _stacks.Room.Enter(USER, 1, 1);
        _stacks.Room.Enter(OTHER, 4, 4);
    }

    [Fact]
    public async Task A_shake_without_control_is_not_sent_and_counts_as_the_rooms_error()
    {
        await AddAsync<WiredActionCinematicCameraShake>("wf_act_cine_camera_shake", [1000, 8]);

        await _stacks.FireAsync(USER);

        _stacks.OperationsOf(USER).Should().BeEmpty();
        _stacks.ErrorCount("CAMERA_NOT_CONTROLLED").Should().Be(1);
    }

    [Fact]
    public async Task Control_comes_before_the_effects_of_its_own_stack()
    {
        await AddAsync<WiredActionCinematicZoomCamera>("wf_act_cine_zoom_camera", [500, 300]);
        await AddAsync<WiredActionCinematicControlCamera>("wf_act_cine_control_camera", CONTROL);

        await _stacks.FireAsync(USER);

        var sent = _stacks.OperationsOf(USER);

        sent.Select(x => x.Action)
            .Should()
            .Equal(WiredActionType.CINEMATIC_CONTROL_CAMERA, WiredActionType.CINEMATIC_ZOOM_CAMERA);
        sent[0].Params.Should().Equal(CONTROL);
        sent[1].Params.Should().Equal(500, 300);
        Cinematic.IsControlled(_stacks.Room.Avatars[USER].PlayerId).Should().BeTrue();
        Cinematic.IsControlled(_stacks.Room.Avatars[OTHER].PlayerId).Should().BeFalse();
    }

    [Fact]
    public async Task A_stop_gives_the_camera_back()
    {
        await ControlAsync(CONTROL);

        await Cinematic.StopAsync(_stacks.Room.Avatars[USER], 400, stopEffects: false, Ct);

        Cinematic.IsControlled(_stacks.Room.Avatars[USER].PlayerId).Should().BeFalse();
        _stacks.OperationsOf(USER)[^1].Params.Should().Equal(400, 0);
    }

    // Official client capture 2026-12-21: Habbo's Stop Camera Control box sent [800, 0] and
    // [800, 1] alike to a user whose camera wired did not control.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task A_stop_is_sent_to_a_user_whose_camera_wired_does_not_control(int stopEffects)
    {
        await AddAsync<WiredActionCinematicStopCamera>(
            "wf_act_cine_stop_camera",
            [800, stopEffects]
        );

        await _stacks.FireAsync(USER);

        _stacks
            .OperationsOf(USER)
            .Should()
            .ContainSingle()
            .Which.Should()
            .Match<WiredCinematicOperationSnapshot>(x =>
                x.Action == WiredActionType.CINEMATIC_STOP_CAMERA
                && x.Params.SequenceEqual(new[] { 800, stopEffects })
            );
    }

    // Official client capture 2026-12-21: Control User Camera, Camera Shake, Move Camera and Zoom
    // Camera of one stack came to the user as one CinematicWired, the control first.
    [Fact]
    public async Task What_one_execution_plays_for_a_user_goes_out_as_one_message()
    {
        await AddAsync<WiredActionCinematicControlCamera>("wf_act_cine_control_camera", CONTROL);
        await _stacks.AddActionAsync<WiredActionCinematicCameraShake>(
            0,
            0,
            "wf_act_cine_camera_shake",
            [1000, 8]
        );
        await _stacks.AddActionAsync<WiredActionCinematicZoomCamera>(
            0,
            0,
            "wf_act_cine_zoom_camera",
            [500, 300]
        );

        await _stacks.FireAsync(USER);

        _stacks
            .Room.Harness.Fakes.SentToPlayer<WiredCinematicMessageComposer>(
                _stacks.Room.Avatars[USER].PlayerId.Value
            )
            .Should()
            .ContainSingle()
            .Which.Operations.Select(x => x.Action)
            .Should()
            .Equal(
                WiredActionType.CINEMATIC_CONTROL_CAMERA,
                WiredActionType.CINEMATIC_CAMERA_SHAKE,
                WiredActionType.CINEMATIC_ZOOM_CAMERA
            );
    }

    // Official client capture 2026-12-21: under a fresh Control User Camera Habbo dropped what the
    // user said, and wired did not hear it; with the chat bar and room speech left, it was said.
    [Theory]
    [InlineData(0, 1, false)]
    [InlineData(1, 0, false)]
    [InlineData(1, 1, true)]
    public async Task A_controlled_user_talks_only_when_the_box_leaves_the_chat_bar(
        int chat,
        int keepsSpeech,
        bool said
    )
    {
        var events = new TestEventBus();
        events.Record<PlayerChatEvent>();
        _stacks.Room.Harness.Room.UseEventSystem(events.System);
        _stacks.Room.Harness.Room.UseCommands(
            new CommandRegistryProvider(new CapturingLogger<ICommandRegistryProvider>())
        );
        await ControlAsync([0, chat, 0, 200, 800, 0, 1, keepsSpeech, 0, 0]);

        await _stacks.Room.Harness.Room.SendChatFromPlayerAsync(
            _stacks.Room.ContextFor(USER),
            RoomChatType.Chat,
            "hello",
            0,
            trackingId: -1,
            recipientName: null,
            Ct
        );

        events.Of<PlayerChatEvent>().Should().HaveCount(said ? 1 : 0);
    }

    // Official client capture 2026-12-21: Habbo's camera error carries WIRD0, not the WIRD2 of
    // its other wired errors.
    [Fact]
    public async Task The_owner_is_told_of_an_effect_without_control_with_the_camera_errors_image()
    {
        await AddAsync<WiredActionCinematicCameraShake>("wf_act_cine_camera_shake", [1000, 8]);

        await _stacks.FireAsync(USER);

        // Filtered by its text: on a loaded machine the room may also be marked heavy.
        _stacks
            .Room.Harness.Fakes.Sent<NotificationDialogMessageComposer>()
            .Where(x => x.Parameters["message"] == "${room.error.wired.camera_not_controlled}")
            .Should()
            .ContainSingle()
            .Which.Parameters["image"]
            .Should()
            .Be("${image.library.url}album1584/WIRD0.png");
    }

    [Fact]
    public async Task Moving_the_camera_sends_where_the_target_is_and_what_it_is()
    {
        await AddAsync<WiredActionCinematicControlCamera>("wf_act_cine_control_camera", CONTROL);
        _stacks.Room.AddFloorItem(40, 6, 7);
        await _stacks.AddActionAsync<WiredActionCinematicMoveCamera>(
            0,
            0,
            "wf_act_cine_move_camera",
            [800, 4, 0],
            stuffIds: [40]
        );

        await _stacks.FireAsync(USER);

        _stacks.OperationsOf(USER)[^1].Params.Should().Equal(800, 4, 6000, 7000, 0, 10, 40);
    }

    [Theory]
    // Damage cannot stay active: a duration of 0 is its shortest. Poison can.
    [InlineData(0, 0, 1000)]
    [InlineData(1, 0, 0)]
    [InlineData(1, 2500, 2500)]
    public async Task An_effect_that_needs_no_control_plays_without_it(
        int type,
        int duration,
        int sent
    )
    {
        await AddAsync<WiredActionCinematicCameraFx>(
            "wf_act_cine_camera_fx",
            [type, duration, 50, 1]
        );

        await _stacks.FireAsync(USER);

        // Only Shock shakes the screen.
        _stacks
            .OperationsOf(USER)
            .Should()
            .ContainSingle()
            .Which.Params.Should()
            .Equal(type, sent, 50, 0);
    }

    [Fact]
    public async Task Darkness_is_lit_around_its_target_without_control()
    {
        await AddAsync<WiredActionCinematicDarkness>(
            "wf_act_cine_darkness",
            [0, 0, 70, 1, 0, 5, 1, 2, 1, 1, 1]
        );

        await _stacks.FireAsync(USER);

        _stacks
            .OperationsOf(USER)
            .Should()
            .ContainSingle()
            .Which.Params.Should()
            .Equal(0, 70, 5, 2, 1, 1, 100, USER);
    }

    [Fact]
    public async Task A_controlled_user_walks_only_when_the_box_lets_them()
    {
        var room = _stacks.Room;

        await ControlAsync(CONTROL);
        (await room.Harness.Room.WalkAvatarToAsync(room.ContextFor(USER), 2, 2, Ct))
            .Should()
            .BeFalse();

        await Cinematic.ControlAsync(
            room.Avatars[USER],
            WiredCameraFreedoms.Walk,
            [.. CONTROL],
            Ct
        );
        (await room.Harness.Room.WalkAvatarToAsync(room.ContextFor(USER), 2, 2, Ct))
            .Should()
            .BeTrue();
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 6)]
    public async Task Taking_the_camera_stops_a_walk_under_way_unless_the_box_leaves_walking(
        int walk,
        int endsAtX
    )
    {
        var room = _stacks.Room;
        var user = room.Avatars[USER];

        (await room.Harness.Room.WalkAvatarToAsync(room.ContextFor(USER), 6, 1, Ct))
            .Should()
            .BeTrue();
        // The first tick begins the step onto (2, 1).
        await TickAvatarsAsync(1);
        user.HasStatus(AvatarStatusType.Move).Should().BeTrue();

        await ControlAsync([walk, 0, 0, 200, 800, 0, 0, 0, 0, 0]);

        user.IsWalking.Should().Be(walk == 1);
        user.HasStatus(AvatarStatusType.Move).Should().Be(walk == 1);

        await TickAvatarsAsync(10);

        (user.X, user.Y).Should().Be((endsAtX, 1));
    }

    // Official client capture 2026-12-27 (lab ctx74, 2/2): under a box that left the user nothing,
    // Habbo's room dropped the use of a lamp and answered the clicks on it and on a bot. The client
    // is what keeps a user from clicking.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task A_controlled_user_uses_furni_only_when_the_box_lets_them_but_may_click(
        int use
    )
    {
        const int LAMP = 40;
        var room = _stacks.Room;
        var lamp = room.AddFloorItem(LAMP, 6, 6, totalStates: 2);
        room.AddBox<WiredTriggerClickFurni>(41, 0, 0, "wf_trg_click_furni");
        (
            await room.SaveAsync<UpdateTriggerMessage>(
                41,
                stuffIds: [LAMP],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();
        await ControlAsync([0, 0, 0, 200, 800, use, 0, 0, 0, 0]);
        var before = _stacks.OperationsOf(USER).Count;

        await room.Harness.Room.ClickItemByIdAsync(room.ContextFor(USER), LAMP, 0, Ct);
        await _stacks.TickAsync();
        await _stacks.Wired.OnAvatarClickedAsync(room.ContextFor(USER), OTHER, Ct);
        await room.Harness.Room.UseItemByIdAsync(room.ContextFor(USER), LAMP, 0, Ct);

        // The click on the lamp fired the control box once more.
        _stacks.OperationsOf(USER).Should().HaveCount(before + 1);
        room.Harness.Fakes.SentToPlayer<WiredClickUserResponseMessageComposer>(
                room.Avatars[USER].PlayerId.Value
            )
            .Should()
            .ContainSingle()
            .Which.ObjectId.Should()
            .Be((RoomObjectId)OTHER);
        lamp.Logic.GetState().Should().Be(use);
    }

    // Official client capture 2026-12-21: with Habbo's camera controlled by a box that left no
    // walking, User Walks to Furni walked the user onto the picked plate.
    [Fact]
    public async Task Walk_to_furni_walks_a_controlled_user_the_box_leaves_no_walking()
    {
        await AddAsync<WiredActionCinematicControlCamera>("wf_act_cine_control_camera", CONTROL);
        _stacks.Room.AddFloorItem(40, 6, 7);
        await _stacks.AddActionAsync<WiredActionUserWalkToFurni>(
            0,
            0,
            "wf_act_user_walk_to_furni",
            stuffIds: [40]
        );

        await _stacks.FireAsync(USER);

        _stacks.Room.Avatars[USER].GoalTileId.Should().Be(_stacks.Room.Map.ToIdx(6, 7));
    }

    // Habbo: User Walks to Furni "only works while the user's camera is controlled by Wired".
    [Fact]
    public async Task Walk_to_furni_leaves_a_user_whose_camera_wired_does_not_control()
    {
        await _stacks.AddTriggerAsync(0, 0);
        _stacks.Room.AddFloorItem(40, 6, 7);
        await _stacks.AddActionAsync<WiredActionUserWalkToFurni>(
            0,
            0,
            "wf_act_user_walk_to_furni",
            stuffIds: [40]
        );

        await _stacks.FireAsync(USER);

        _stacks.Room.Avatars[USER].GoalTileId.Should().NotBe(_stacks.Room.Map.ToIdx(6, 7));
        _stacks.ErrorCount("CAMERA_NOT_CONTROLLED").Should().Be(1);
    }

    [Fact]
    public async Task A_user_may_skip_only_when_the_box_lets_them()
    {
        var ctx = _stacks.Room.ContextFor(USER);

        await ControlAsync(CONTROL);
        await Cinematic.SkipAsync(ctx, canModifyWired: false, Ct);
        Cinematic.IsControlled(ctx.PlayerId).Should().BeTrue();

        // "Users with Wired modify rights can always skip."
        await Cinematic.SkipAsync(ctx, canModifyWired: true, Ct);
        Cinematic.IsControlled(ctx.PlayerId).Should().BeFalse();
        _stacks.OperationsOf(USER)[^1].Action.Should().Be(WiredActionType.CINEMATIC_STOP_CAMERA);
    }

    [Fact]
    public async Task Speech_without_control_is_not_shown_and_keeps_no_card()
    {
        await _stacks.AddTriggerAsync(0, 0);
        await _stacks.AddActionAsync<WiredActionCinematicSpeech>(
            0,
            0,
            "wf_act_cine_speech",
            [1, 0, 4000, 1, 1, 0, 1, 0, 1, 1, 0, 1],
            "Hello there"
        );

        await _stacks.FireAsync(USER);

        _stacks.OperationsOf(USER).Should().BeEmpty();
        _stacks.ErrorCount("CAMERA_NOT_CONTROLLED").Should().Be(1);
    }

    [Fact]
    public async Task Next_counts_once_and_not_before_it_shows()
    {
        var progress = await _stacks.AddUserVariableAsync("progress");
        await _stacks.GiveAsync(progress, USER, 3);
        // "Next" after 2 s; adds 1 when it is pressed.
        await SpeakAsync(progress, [1, 0, 4000, 1, 1, 2000, 1, 0, 1, 1, 0, 1]);

        var speech = _stacks.OperationsOf(USER)[^1];
        speech.Action.Should().Be(WiredActionType.CINEMATIC_SPEECH);
        speech.Text.Should().Be("Hello there");
        speech.Params.Should().Equal(100, USER, 0, 1, 2000, speech.Params[5], 0);

        await DoneAsync(speech.Params[5], WiredSpeechDoneReasonType.Next);
        _stacks.ValueOf(progress, USER).Should().Be(3, "the button was not there yet");

        _stacks.Room.Clock.AdvanceMs(2_000);
        // The card has no timeout, and another card's id is nobody's.
        await DoneAsync(speech.Params[5], WiredSpeechDoneReasonType.Timeout);
        await DoneAsync(speech.Params[5] + 1, WiredSpeechDoneReasonType.Next);
        _stacks.ValueOf(progress, USER).Should().Be(3);

        await DoneAsync(speech.Params[5], WiredSpeechDoneReasonType.Next);
        await DoneAsync(speech.Params[5], WiredSpeechDoneReasonType.Next);
        _stacks.ValueOf(progress, USER).Should().Be(4);
    }

    [Fact]
    public async Task A_card_given_up_while_its_speaker_is_there_changes_nothing()
    {
        var progress = await _stacks.AddUserVariableAsync("progress");
        await _stacks.GiveAsync(progress, USER, 3);
        await SpeakAsync(progress, [1, 0, 4000, 1, 1, 0, 1, 0, 1, 1, 0, 31]);
        var id = _stacks.OperationsOf(USER)[^1].Params[5];

        await DoneAsync(id, WiredSpeechDoneReasonType.Cancelled);

        _stacks.ValueOf(progress, USER).Should().Be(3);
    }

    [Fact]
    public async Task A_speakers_next_card_replaces_the_first_and_ends_it()
    {
        var progress = await _stacks.AddUserVariableAsync("progress");
        await _stacks.GiveAsync(progress, USER, 3);
        // Counts only when it is replaced (4).
        await SpeakAsync(progress, [1, 0, 4000, 1, 1, 0, 1, 0, 1, 1, 0, 4]);
        _stacks.ValueOf(progress, USER).Should().Be(3);

        await _stacks.FireAsync(USER);

        _stacks.ValueOf(progress, USER).Should().Be(4);
    }

    [Fact]
    public async Task Leaving_forgets_the_control()
    {
        await ControlAsync(CONTROL);
        var player = _stacks.Room.Avatars[USER];

        await _stacks.Room.Harness.Room.PublishRoomEventAsync(
            new PlayerLeftEvent
            {
                RoomId = 1,
                CausedBy = _stacks.Room.ContextFor(USER),
                PlayerId = player.PlayerId,
                ObjectId = player.ObjectId,
            },
            Ct
        );

        Cinematic.IsControlled(player.PlayerId).Should().BeFalse();
    }

    private async Task TickAvatarsAsync(int ticks)
    {
        for (var tick = 0; tick < ticks; tick++)
        {
            _avatarNow += 10_000;
            await _stacks.Room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_avatarNow, Ct);
        }
    }

    private async Task AddAsync<T>(string logic, int[] intParams)
        where T : class, Turbo.Primitives.Rooms.Object.Logic.IRoomObjectLogic
    {
        await _stacks.AddTriggerAsync(0, 0);
        await _stacks.AddActionAsync<T>(0, 0, logic, intParams);
    }

    private async Task ControlAsync(int[] intParams)
    {
        await AddAsync<WiredActionCinematicControlCamera>("wf_act_cine_control_camera", intParams);
        await _stacks.FireAsync(USER);
    }

    private async Task SpeakAsync(
        Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables.WiredVariableUser variable,
        int[] intParams
    )
    {
        await _stacks.AddActionAsync<WiredActionCinematicControlCamera>(
            0,
            0,
            "wf_act_cine_control_camera",
            CONTROL
        );
        await _stacks.AddTriggerAsync(0, 0);
        await _stacks.AddActionAsync<WiredActionCinematicSpeech>(
            0,
            0,
            "wf_act_cine_speech",
            intParams,
            "Hello there",
            variableIds: [variable.GetVarSnapshot().VariableId.ToString(), ""]
        );
        await _stacks.FireAsync(USER);
    }

    private Task DoneAsync(int speechId, WiredSpeechDoneReasonType reason) =>
        _stacks.Room.Harness.Room.WiredCinematicSpeechDoneAsync(
            _stacks.Room.ContextFor(USER),
            speechId,
            reason,
            Ct
        );
}
