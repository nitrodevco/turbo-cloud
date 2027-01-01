using FluentAssertions;
using Turbo.Commands;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Chat;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>The boxes client build 140 added besides the windows, the menus and the camera.</summary>
public sealed class WiredBuild140BoxTests
{
    private const int USER = 5;
    private const int OTHER = 6;
    private const int THIRD = 7;
    private const int BOX = 1;

    private readonly WiredStacks _stacks = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WiredRoom Room => _stacks.Room;

    public WiredBuild140BoxTests()
    {
        var events = new TestEventBus();

        events.Record<PlayerChatEvent>();
        Room.Harness.Room.UseEventSystem(events.System);
        Room.Harness.Room.UseCommands(
            new CommandRegistryProvider(new CapturingLogger<ICommandRegistryProvider>())
        );
        Room.Enter(USER, 1, 1);
        Room.Harness.State.PlayerIdsWithRights.Add(100 + USER);
        Room.Harness.State.RoomSnapshot = Room.Harness.State.RoomSnapshot with
        {
            WiredModifyPermissionMask = WiredPermissionFlags.Rights,
        };
    }

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(72, 9, 648)]
    [InlineData(80, 1, 737)]
    [InlineData(80, 9, 745)]
    [InlineData(81, 1, 746)]
    public void A_packs_samples_have_the_clients_numbers(int pack, int sample, int id) =>
        WiredTraxPacks.SampleIdOf(pack, sample).Should().Be(id);

    [Fact]
    public async Task Trax_needs_its_pack_in_the_room_when_saved_and_when_it_plays()
    {
        Room.AddBox<WiredActionPlayTraxSound>(BOX, 0, 0, "wf_act_play_trax_sound");

        (await SaveErrorAsync([3, 0, 2, 1, 0, 0]))
            .Should()
            .Be("wiredfurni.error.trax_sound.pack_not_in_room");
        (await SaveErrorAsync([79, 0, 2, 1, 0, 0]))
            .Should()
            .Be("wiredfurni.error.trax_sound.invalid_configuration");

        Room.AddFloorItem(40, 8, 8, className: "sound_set_3");
        (await SaveErrorAsync([3, 0, 2, 1, 0, 0])).Should().BeNull();
        await _stacks.AddTriggerAsync(0, 0);
        await _stacks.FireAsync(USER);

        Room.Harness.Fakes.SentToRoom<WiredPlaySampleMessageComposer>()
            .Should()
            .ContainSingle()
            .Which.SampleId.Should()
            .Be(20);

        Room.Harness.State.ItemsById.Remove(40);
        await _stacks.FireAsync(USER);

        Room.Harness.Fakes.SentToRoom<WiredPlaySampleMessageComposer>().Should().ContainSingle();
        _stacks.ErrorCount("TRAX_PACK_NOT_IN_ROOM").Should().Be(1);
    }

    // Official client capture 2026-12-23: 100 plays of three picked packs gave sample 2 39 times,
    // 38 30 times and 182 31 times; a picked furni that is no pack never silenced a play.
    [Fact]
    public async Task Trax_plays_from_one_of_the_picked_packs_drawn_each_time()
    {
        Room.AddFloorItem(40, 8, 8, className: "sound_set_1");
        Room.AddFloorItem(41, 8, 6, className: "sound_set_21");
        Room.AddFloorItem(42, 8, 4, className: "sound_set_5");
        Room.AddFloorItem(43, 8, 2);
        await _stacks.AddTriggerAsync(0, 0);
        await _stacks.AddActionAsync<WiredActionPlayTraxSound>(
            0,
            0,
            "wf_act_play_trax_sound",
            [80, 0, 2, 0, 1, 0],
            stuffIds: [43, 40, 41, 42]
        );

        for (var i = 0; i < 60; i++)
            await _stacks.FireAsync(USER);

        var played = Room.Harness.Fakes.SentToRoom<WiredPlaySampleMessageComposer>();
        played.Should().HaveCount(60);
        played.Select(x => x.SampleId).Distinct().Should().BeEquivalentTo([2, 38, 182]);
    }

    [Fact]
    public async Task The_room_does_not_wait_for_a_sample_to_reach_the_users_it_plays_for()
    {
        Room.AddFloorItem(40, 8, 8, className: "sound_set_3");
        await _stacks.AddTriggerAsync(0, 0);
        await _stacks.AddActionAsync<WiredActionPlayTraxSound>(
            0,
            0,
            "wf_act_play_trax_sound",
            [3, 0, 2, 1, 0, 1]
        );

        await Room.Harness.Fakes.WithoutAnswersToSendsAsync(() => _stacks.FireAsync(USER));

        Room.Harness.Fakes.SentToPlayer<WiredPlaySampleMessageComposer>(100 + USER)
            .Should()
            .ContainSingle()
            .Which.SampleId.Should()
            .Be(20);
    }

    // Official client capture 2026-12-23: 0 was stored as 1, 10 as 9.
    [Theory]
    [InlineData(0, 1)]
    [InlineData(10, 9)]
    public async Task Trax_pulls_its_sample_into_the_packs(int sent, int stored)
    {
        Room.AddFloorItem(40, 8, 8, className: "sound_set_5");
        var box = Room.AddBox<WiredActionPlayTraxSound>(BOX, 0, 0, "wf_act_play_trax_sound");

        (await SaveErrorAsync([5, 0, sent, 1, 0, 0])).Should().BeNull();

        box.GetSnapshot().IntParams[2].Should().Be(stored);
    }

    [Fact]
    public async Task Only_its_audience_sees_a_line_set_speech_visibility_narrows()
    {
        Room.Enter(OTHER, 2, 2);
        Room.Enter(THIRD, 3, 3);
        await AddSaysAsync();
        await AddVisibilityAsync(4);

        await SayAsync("psst, over here");
        await SayAsync("hello");

        // The audience is the triggering user alone.
        LinesTo(USER).Should().ContainSingle().Which.SpeechVisibilityColor.Should().Be(4);
        LinesTo(OTHER).Should().BeEmpty();
        Room.Harness.Fakes.SentToRoom<ChatMessageComposer>()
            .Should()
            .ContainSingle()
            .Which.Text.Should()
            .Be("hello");
    }

    // Official client capture 2026-12-23: the speaker outside the audience was sent nothing at all.
    [Fact]
    public async Task A_speaker_outside_the_audience_is_not_sent_their_own_line()
    {
        Room.Enter(OTHER, 2, 2);
        await AddSaysAsync();
        await AddVisibilityAsync(4, WiredPlayerSourceType.SelectorUsers);

        await SayAsync("psst, over here");

        LinesTo(USER).Should().BeEmpty();
        LinesTo(OTHER).Should().BeEmpty();
        Room.Harness.Fakes.SentToRoom<ChatMessageComposer>().Should().BeEmpty();
    }

    // Official client capture 2026-12-23: with colours 3 and 5 in one stack a line had either, and
    // still did when the box of colour 5 let nobody see it.
    [Theory]
    [InlineData(WiredPlayerSourceType.TriggeredUser)]
    [InlineData(WiredPlayerSourceType.SelectorUsers)]
    public async Task Of_two_visibilities_a_line_has_the_colour_of_either(
        WiredPlayerSourceType second
    )
    {
        await AddSaysAsync();
        await AddVisibilityAsync(3);
        await AddVisibilityAsync(5, second);

        for (var i = 0; i < 40; i++)
        {
            await SayAsync("psst");
            // Slow enough not to be flooding.
            Room.Clock.Advance(TimeSpan.FromSeconds(10));
        }

        LinesTo(USER).Should().HaveCount(40);
        LinesTo(USER)
            .Select(x => x.SpeechVisibilityColor)
            .Distinct()
            .Should()
            .BeEquivalentTo(new int?[] { 3, 5 });
    }

    // It works before its stack does, so there is nothing to delay.
    [Theory]
    [InlineData(new[] { 0 }, 0, null)]
    [InlineData(new[] { 8 }, 0, null)]
    [InlineData(new int[0], 0, null)]
    [InlineData(new[] { -1 }, 0, "wiredfurni.error.speech_visibility.invalid_color")]
    [InlineData(new[] { 9 }, 0, "wiredfurni.error.speech_visibility.invalid_color")]
    [InlineData(new[] { 1 }, 4, "wiredfurni.error.invalid_delay")]
    public async Task Set_speech_visibility_is_saved_with_a_colour_and_no_delay(
        int[] intParams,
        int delay,
        string? error
    )
    {
        Room.AddBox<WiredActionSetSpeechVisibility>(BOX, 0, 0, "wf_act_set_speech_visibility");

        (await SaveErrorAsync(intParams, delay: delay)).Should().Be(error);
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(HotelEffects.LAST, false)]
    [InlineData(HotelEffects.LAST + 1, true)]
    [InlineData(int.MaxValue, true)]
    public async Task The_sandbox_box_takes_an_effect_the_hotel_has(int effectId, bool refused)
    {
        Room.AddBox<WiredActionGiveUserEffectSandbox>(BOX, 0, 0, "wf_act_give_user_effect_sandbox");

        (await SaveErrorAsync([effectId]))
            .Should()
            .Be(refused ? "wiredfurni.error.user_effect.invalid_sandbox_effect" : null);
    }

    [Fact]
    public async Task A_group_the_saver_does_not_own_is_refused()
    {
        Room.AddBox<WiredActionInviteToGroup>(BOX, 0, 0, "wf_act_invite_group");

        (await SaveErrorAsync([12])).Should().Be("wiredfurni.error.group_not_owned");
    }

    [Theory]
    [InlineData(0, true, true)]
    [InlineData(0, false, false)]
    [InlineData(1, false, true)]
    [InlineData(1, true, false)]
    public async Task Group_membership_fires_for_its_group_and_its_side(
        int onLeaving,
        bool joined,
        bool fires
    )
    {
        var box = Room.AddBox<WiredTriggerGroupMembership>(BOX, 0, 0, "wf_trg_group_membership");
        (await Room.SaveAsync<UpdateTriggerMessage>(BOX, [onLeaving], stringParam: "12"))
            .Should()
            .BeTrue();
        await box.LoadWiredAsync(Ct);

        (await box.MatchesEventAsync(Membership(12, joined), Ct)).Should().Be(fires);
        (await box.MatchesEventAsync(Membership(13, joined), Ct)).Should().BeFalse();
    }

    // Official client capture 2026-12-27 (lab ctx72, 2/2 each): a walk across two 3x3 football
    // pitches side by side. A box of a client before build 140 has no param.
    [Theory]
    [InlineData(new int[0], 1)]
    [InlineData(new[] { 0 }, 1)]
    [InlineData(new[] { 1 }, 3)]
    public async Task Walk_on_fires_on_each_step_only_when_told_to(int[] intParams, int times)
    {
        await AddPitchAsync(furni: 40, x: 2, trigger: 41, says: "on P");
        await AddPitchAsync(furni: 50, x: 5, trigger: 51, says: "on Q");

        await new RoomWalks(Room).WalkAsync(Room.Avatars[USER], 9, 1);
        await _stacks.TickAsync();

        Room.Harness.Fakes.SentToPlayer<WhisperMessageComposer>(100 + USER)
            .Select(x => x.Text)
            .Should()
            .Equal([.. Enumerable.Repeat("on P", times), .. Enumerable.Repeat("on Q", times)]);

        async Task AddPitchAsync(int furni, int x, int trigger, string says)
        {
            Room.AddFloorItem(furni, x, 0, width: 3, length: 3);
            Room.AddBox<WiredTriggerWalkOnFurni>(trigger, x, 8, "wf_trg_walks_on_furni");
            (
                await Room.SaveAsync<UpdateTriggerMessage>(
                    trigger,
                    intParams,
                    stuffIds: [furni],
                    furniSources:
                    [
                        [WiredFurniSourceType.SelectedItems],
                    ]
                )
            )
                .Should()
                .BeTrue();
            await _stacks.AddActionAsync<WiredActionShowMessage>(
                x,
                8,
                "wf_act_show_message",
                [0, 202, -1],
                says,
                playerSources:
                [
                    [WiredPlayerSourceType.TriggeredUser],
                ]
            );
        }
    }

    [Fact]
    public void Wired_invites_one_user_ten_times_a_minute()
    {
        for (var i = 0; i < 10; i++)
            _stacks.Wired.TryTakeGroupInvitation(100 + USER).Should().BeTrue();

        _stacks.Wired.TryTakeGroupInvitation(100 + USER).Should().BeFalse();
        _stacks.Wired.TryTakeGroupInvitation(100 + OTHER).Should().BeTrue();
        _stacks.ErrorCount("GROUP_INVITATION_LIMIT").Should().Be(1);

        Room.Clock.AdvanceMs(60_000);
        _stacks.Wired.TryTakeGroupInvitation(100 + USER).Should().BeTrue();
    }

    private static PlayerGuildMembershipChangedEvent Membership(int groupId, bool joined) =>
        new()
        {
            RoomId = 1,
            CausedBy = Turbo.Primitives.Action.ActionContext.CreateForSystem(1),
            PlayerId = 100 + USER,
            GuildId = Turbo.Primitives.Guilds.GuildId.Parse(groupId),
            Joined = joined,
        };

    private Task SayAsync(string text) =>
        Room.Harness.Room.ChatSystem.SendChatFromPlayerAsync(
            Room.ContextFor(USER),
            RoomChatType.Chat,
            text,
            0,
            0,
            null,
            Ct
        );

    private async Task AddSaysAsync()
    {
        Room.AddBox<WiredTriggerHabboSaysKeyword>(BOX, 0, 0, "wf_trg_says_something");
        (await Room.SaveAsync<UpdateTriggerMessage>(BOX, [0, 0, 0], stringParam: "psst"))
            .Should()
            .BeTrue();
    }

    /// <summary>With nothing selected in the stack, <c>SelectorUsers</c> is nobody.</summary>
    private Task AddVisibilityAsync(
        int color,
        WiredPlayerSourceType audience = WiredPlayerSourceType.TriggeredUser
    ) =>
        _stacks.AddActionAsync<WiredActionSetSpeechVisibility>(
            0,
            0,
            "wf_act_set_speech_visibility",
            [color],
            playerSources:
            [
                [audience],
            ]
        );

    private List<ChatMessageComposer> LinesTo(int objectId) =>
        [.. Room.Harness.Fakes.SentToPlayer<ChatMessageComposer>(100 + objectId)];

    private async Task<string?> SaveErrorAsync(
        int[] intParams,
        int[]? stuffIds = null,
        int delay = 0
    )
    {
        var result = await Room.SaveWithResultAsync<UpdateActionMessage>(
            BOX,
            intParams,
            stuffIds,
            definitionSpecifics: [delay],
            actor: Room.ContextFor(USER)
        );

        await _stacks.BuildAsync(0, 0);

        return result.IsSaved ? null : result.ErrorKey;
    }
}
