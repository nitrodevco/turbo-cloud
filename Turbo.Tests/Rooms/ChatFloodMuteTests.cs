using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Players.Grains;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Tests.Commands;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A chat flood mute is the player's, not the room's: leaving the room does not end it, and the
/// next one refuses their chat until it runs out.
/// </summary>
public sealed class ChatFloodMuteTests
{
    private const int PLAYER = 2;

    // What the player's presence keeps between the rooms.
    private DateTime? _kept;

    [Fact]
    public async Task ThePlayersNextRoom_RefusesTheirChatUntilTheMuteEnds()
    {
        var first = Room();
        var next = Room();

        first.AddPlayer(PLAYER);
        await FloodAsync(first);
        first.FloodNoticesTo(PLAYER).Should().ContainSingle().Which.Seconds.Should().Be(30);

        next.AddPlayer(PLAYER);
        next.Harness.Clock.AdvanceMs(10_000);

        foreach (var type in new[] { RoomChatType.Chat, RoomChatType.Shout })
            (await next.SayAsync(PLAYER, "still here", type)).Should().BeFalse();

        next.SaidToRoom().Should().BeEmpty();

        next.Harness.Clock.AdvanceMs(19_999);
        (await next.SayAsync(PLAYER, "not yet")).Should().BeFalse();

        next.Harness.Clock.AdvanceMs(1);
        (await next.SayAsync(PLAYER, "hello")).Should().BeTrue();
        next.SaidToRoom().Should().Equal("hello");
    }

    // A client that kept its count sends nothing meanwhile; one that connected again has none.
    [Fact]
    public async Task AClientThatLostItsCount_IsToldOnceWhatIsLeft()
    {
        var room = Room();

        _kept = room.UtcNow.AddSeconds(21.5);
        room.AddPlayer(PLAYER);

        await room.SayAsync(PLAYER, "hello");
        await room.SayAsync(PLAYER, "hello?");

        room.FloodNoticesTo(PLAYER).Should().ContainSingle().Which.Seconds.Should().Be(22);
        room.SaidToRoom().Should().BeEmpty();
    }

    [Fact]
    public async Task LeavingAndComingBack_DoesNotEndTheMute()
    {
        var room = Room();

        room.AddPlayer(PLAYER);
        await FloodAsync(room);
        var said = room.SaidToRoom().Count();

        await room.Harness.Room.ChatSystem.OnRoomEventAsync(
            new PlayerLeftEvent
            {
                RoomId = room.Harness.Room.RoomId,
                CausedBy = ActionContext.CreateForPlayer(PLAYER, room.Harness.Room.RoomId),
                PlayerId = PLAYER,
                ObjectId = PLAYER,
            },
            TestContext.Current.CancellationToken
        );

        (await room.SayAsync(PLAYER, "back")).Should().BeFalse();
        room.SaidToRoom().Should().HaveCount(said);
    }

    [Fact]
    public async Task AMuteThatRanOutOnTheWay_HoldsNothingAndIsAskedForOnce()
    {
        var room = Room();

        _kept = room.UtcNow.AddSeconds(-1);
        room.AddPlayer(PLAYER);

        (await room.SayAsync(PLAYER, "one")).Should().BeTrue();
        (await room.SayAsync(PLAYER, "two")).Should().BeTrue();

        room.FloodNoticesTo(PLAYER).Should().BeEmpty();
        room.Harness.Fakes.Log.Of(nameof(IPlayerPresenceGrain.GetChatFloodMutedUntilAsync))
            .Should()
            .ContainSingle();
    }

    [Fact]
    public async Task AHolderOfTheFloodBypass_IsNotHeldByAMuteTheyCameInWith()
    {
        var room = Room();

        _kept = room.UtcNow.AddSeconds(20);
        room.AddPlayer(PLAYER, PermissionNodes.Chat.FLOOD_BYPASS);

        (await room.SayAsync(PLAYER, "hello")).Should().BeTrue();
        room.FloodNoticesTo(PLAYER).Should().BeEmpty();
    }

    private static async Task FloodAsync(CommandRoomFixture room)
    {
        for (var line = 0; line <= room.FloodLimit; line++)
            await room.SayAsync(PLAYER, "hello");
    }

    private CommandRoomFixture Room()
    {
        var room = new CommandRoomFixture();

        room.Harness.Fakes.Handlers[nameof(IPlayerPresenceGrain.GetChatFloodMutedUntilAsync)] = _ =>
            Task.FromResult(_kept);
        room.Harness.Fakes.Handlers[nameof(IPlayerPresenceGrain.SetChatFloodMutedUntilAsync)] =
            call =>
            {
                _kept = (DateTime)call.Args[0]!;

                return Task.CompletedTask;
            };

        return room;
    }
}
