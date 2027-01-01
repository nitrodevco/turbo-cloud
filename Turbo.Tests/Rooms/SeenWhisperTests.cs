using FluentAssertions;
using Turbo.Commands;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Chat;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// <c>chat.whisper.view_any</c>: its holder is sent every line in the room that only some are, a
/// whisper with who it was to, and nobody else is sent anything more than before.
/// </summary>
public sealed class SeenWhisperTests
{
    private const int SPEAKER = 11;
    private const int LISTENER = 12;
    private const int BYSTANDER = 13;
    private const int STAFF = 14;
    private const int SAYS = 1;

    private readonly WiredStacks _stacks = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WiredRoom Room => _stacks.Room;

    public SeenWhisperTests()
    {
        Room.Harness.Room.UseEventSystem(new TestEventBus().System);
        Room.Harness.Room.UseCommands(
            new CommandRegistryProvider(new CapturingLogger<ICommandRegistryProvider>())
        );

        Room.Enter(SPEAKER, 1, 1, "speaker");
        Room.Enter(LISTENER, 2, 2, "listener");
        Room.Enter(BYSTANDER, 3, 3, "bystander");
        Room.Enter(STAFF, 4, 4, "staff");
        Permit(STAFF);
    }

    [Theory]
    [InlineData("listener", "To listener: meet me outside")]
    [InlineData("LISTENER", "To listener: meet me outside")]
    [InlineData("nobody", "To nobody: meet me outside")]
    [InlineData("speaker", "To speaker: meet me outside")]
    public async Task A_whisper_reaches_a_holder_with_who_it_was_to(string to, string seen)
    {
        await SayAsync("meet me outside", RoomChatType.Whisper, to);

        var line = LinesTo(STAFF).Should().ContainSingle().Subject;
        line.Should().BeOfType<WhisperMessageComposer>();
        line.ObjectId.Value.Should().Be(SPEAKER);
        line.Text.Should().Be(seen);
        TextsTo(SPEAKER).Should().Equal("meet me outside");
        TextsTo(BYSTANDER).Should().BeEmpty();
    }

    [Fact]
    public async Task Nobody_without_the_permission_is_sent_a_whisper_between_others()
    {
        Permit(STAFF, PermissionNodes.Moderation.TOOL);

        await SayAsync("meet me outside", RoomChatType.Whisper, "listener");

        TextsTo(LISTENER).Should().Equal("meet me outside");
        TextsTo(STAFF).Should().BeEmpty();
    }

    [Fact]
    public async Task A_whisper_to_or_from_a_holder_reaches_them_once_as_it_was_said()
    {
        await SayAsync("for you", RoomChatType.Whisper, "staff");
        await SayAsync("from me", RoomChatType.Whisper, "listener", STAFF);

        TextsTo(STAFF).Should().Equal("for you", "from me");
    }

    [Fact]
    public async Task What_everyone_hears_reaches_a_holder_once()
    {
        await SayAsync("hello all", RoomChatType.Chat);
        await SayAsync("HELLO ALL", RoomChatType.Shout);

        LinesTo(STAFF).Should().BeEmpty();
        Room.Harness.Fakes.SentToRoom<ChatMessageComposer>().Should().HaveCount(2);
    }

    // Outside the audience of a Set Speech Visibility box, with its colour and no name before it.
    [Theory]
    [InlineData(WiredPlayerSourceType.TriggeredUser, 1)]
    [InlineData(WiredPlayerSourceType.SelectorUsers, 0)]
    public async Task A_line_wired_shows_to_some_reaches_a_holder_too(
        WiredPlayerSourceType audience,
        int toSpeaker
    )
    {
        await AddSaysAsync(hide: false);
        await _stacks.AddActionAsync<WiredActionSetSpeechVisibility>(
            0,
            0,
            "wf_act_set_speech_visibility",
            [4],
            playerSources:
            [
                [audience],
            ]
        );

        await SayAsync("psst, over here", RoomChatType.Chat);

        var line = LinesTo(STAFF).Should().ContainSingle().Subject;
        line.Text.Should().Be("psst, over here");
        line.SpeechVisibilityColor.Should().Be(4);
        LinesTo(SPEAKER).Should().HaveCount(toSpeaker);
        LinesTo(BYSTANDER).Should().BeEmpty();
        Room.Harness.Fakes.SentToRoom<ChatMessageComposer>().Should().BeEmpty();
    }

    // Habbo sends its speaker a hidden line as a whisper to themself, so that is whom it is to.
    [Fact]
    public async Task A_line_wired_hides_reaches_a_holder_too()
    {
        await AddSaysAsync(hide: true);

        await SayAsync("psst, open up", RoomChatType.Chat);

        LinesTo(STAFF)
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeOfType<WhisperMessageComposer>()
            .Which.Text.Should()
            .Be("To speaker: psst, open up");
        TextsTo(SPEAKER).Should().Equal("psst, open up");
        LinesTo(BYSTANDER).Should().BeEmpty();
    }

    [Fact]
    public async Task A_holders_own_word_filter_and_the_hotels_wording_apply()
    {
        Room.Harness.Fakes.Handlers["GetTextAsync"] = _ =>
            Task.FromResult<string?>("%1% (para %0%)");
        await Room.Harness.Room.SetPlayerCustomFilterWordsAsync(100 + STAFF, ["pineapple"], Ct);

        await SayAsync("secret pineapple", RoomChatType.Whisper, "listener");

        TextsTo(STAFF).Should().Equal("secret bobba (para listener)");
        TextsTo(LISTENER).Should().Equal("secret pineapple");
    }

    private void Permit(int objectId, string node = PermissionNodes.Chat.WHISPER_VIEW_ANY) =>
        Room.Avatars[objectId]
            .SetPermissions(
                ResolvedPermissionsSnapshot.EMPTY with
                {
                    Granted = [PermissionNodes.Chat.SPEAK, node],
                }
            );

    private Task SayAsync(
        string text,
        RoomChatType type,
        string? recipient = null,
        int speaker = SPEAKER
    ) =>
        Room.Harness.Room.ChatSystem.SendChatFromPlayerAsync(
            Room.ContextFor(speaker),
            type,
            text,
            0,
            -1,
            recipient,
            Ct
        );

    private async Task AddSaysAsync(bool hide)
    {
        Room.AddBox<WiredTriggerHabboSaysKeyword>(SAYS, 0, 0, "wf_trg_says_something");
        (
            await Room.SaveAsync<UpdateTriggerMessage>(
                SAYS,
                [0, 0, hide ? 1 : 0],
                stringParam: "psst"
            )
        )
            .Should()
            .BeTrue();
    }

    private List<ChatMessageComposer> LinesTo(int objectId) =>
        [.. Room.Harness.Fakes.SentToPlayer<ChatMessageComposer>(100 + objectId)];

    private IEnumerable<string> TextsTo(int objectId) => LinesTo(objectId).Select(x => x.Text);
}
