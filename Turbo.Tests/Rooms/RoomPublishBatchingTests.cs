using FluentAssertions;
using Orleans;
using Turbo.Primitives.Messages.Outgoing.Room.Action;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Watching;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// What a call into a room, or its tick, sends to everyone in it goes out when the call or tick
/// ends, as one stream item where it can and in the order it was sent
/// (<c>RoomGrain.PublishToRoomAsync</c>): every stream item is a call to each player's presence.
/// What would change the order of the room's packets, or of a player's packets held behind them,
/// still parts the items: a send to all but some players, a send that releases a hold.
/// </summary>
public sealed class RoomPublishBatchingTests
{
    private const int WATCHER = 77;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public RoomPublishBatchingTests()
    {
        _room.Harness.Fakes.Handlers["GetResolvedAsync"] = _ =>
            Task.FromResult(ResolvedPermissionsSnapshot.EMPTY);
    }

    [Fact]
    public async Task A_call_sends_to_the_room_when_it_ends_as_one_item_in_order()
    {
        var room = _room.Harness.Room;
        var publishedDuringTheCall = -1;

        await CallAsync(async () =>
        {
            await room.SendComposerToRoomAsync(Sleep(1), Ct);
            room.SendComposerToRoomAndForget(Sleep(2));
            await room.SendComposersToRoomAsync([Sleep(3), Sleep(4)], Ct);
            publishedDuringTheCall = Publishes().Count;
        });

        publishedDuringTheCall.Should().Be(0);
        var publish = Publishes().Should().ContainSingle().Subject;
        publish.Composers.Should().Equal(Sleep(1), Sleep(2), Sleep(3), Sleep(4));
        publish.ExcludedPlayerIds.Should().BeNull();
        publish.ReleasesHold.IsNone.Should().BeTrue();
    }

    [Fact]
    public async Task A_call_that_fails_still_sends_what_it_sent()
    {
        var room = _room.Harness.Room;

        var call = () =>
            CallAsync(async () =>
            {
                await room.SendComposerToRoomAsync(Sleep(1), Ct);

                throw new InvalidOperationException("the call failed after its send");
            });

        await call.Should().ThrowAsync<InvalidOperationException>();
        Publishes().Should().ContainSingle().Which.Composers.Should().Equal(Sleep(1));
    }

    [Fact]
    public async Task A_send_to_all_but_some_players_is_an_item_of_its_own_between_the_others()
    {
        var room = _room.Harness.Room;

        await CallAsync(async () =>
        {
            await room.SendComposerToRoomAsync(Sleep(1), Ct);
            await room.SendComposerToRoomExceptAsync(Sleep(2), [(PlayerId)42], Ct);
            await room.SendComposerToRoomAsync(Sleep(3), Ct);
            await room.SendComposerToRoomAsync(Sleep(4), Ct);
        });

        var publishes = Publishes();
        publishes.Should().HaveCount(3);
        publishes[0].Composers.Should().Equal(Sleep(1));
        publishes[0].ExcludedPlayerIds.Should().BeNull();
        publishes[1].Composers.Should().Equal(Sleep(2));
        publishes[1].ExcludedPlayerIds.Should().Equal((PlayerId)42);
        publishes[2].Composers.Should().Equal(Sleep(3), Sleep(4));
        publishes[2].ExcludedPlayerIds.Should().BeNull();
        publishes.Select(x => x.Sequence).Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task A_hold_is_released_after_what_was_sent_before_it_and_before_what_follows()
    {
        var room = _room.Harness.Room;
        var hold = new OutboundHold((PlayerId)42, 7);

        await CallAsync(async () =>
        {
            await room.SendComposerToRoomAsync(Sleep(1), Ct);
            await room.SendComposerToRoomAsync(Sleep(2), hold, Ct);
            await room.SendComposerToRoomAsync(Sleep(3), Ct);
        });

        var publishes = Publishes();
        publishes.Should().HaveCount(2);
        publishes[0].Composers.Should().Equal(Sleep(1), Sleep(2));
        publishes[0].ReleasesHold.Should().Be(hold);
        publishes[1].Composers.Should().Equal(Sleep(3));
        publishes[1].ReleasesHold.IsNone.Should().BeTrue();
    }

    [Fact]
    public async Task A_tick_sends_what_each_of_its_parts_sent_as_one_item_when_it_ends()
    {
        // Nobody in the room, so the tick sends no avatar update of its own.
        var room = _room.Harness.Room;
        var now = _room.Harness.NowMs();
        room.TimerSystem.ScheduleAt((RoomObjectId)10, now - 1, async ct =>
        {
            await room.SendComposerToRoomAsync(Sleep(1), ct);
            room.SendComposerToRoomAndForget(Sleep(2));
        });
        room.TimerSystem.ScheduleAt((RoomObjectId)11, now, ct =>
            room.SendComposerToRoomAsync(Sleep(3), ct)
        );

        await room.ProcessRoomTickAsync(Ct);

        Publishes()
            .Should()
            .ContainSingle()
            .Which.Composers.Should()
            .Equal(Sleep(1), Sleep(2), Sleep(3));
    }

    [Fact]
    public async Task Outside_a_call_or_the_tick_a_send_goes_out_at_once()
    {
        await _room.Harness.Room.SendComposerToRoomAsync(Sleep(1), Ct);

        Publishes().Should().ContainSingle().Which.Composers.Should().Equal(Sleep(1));
    }

    [Fact]
    public async Task A_watch_view_taken_in_a_call_counts_what_the_call_sent_before_it()
    {
        var room = _room.Harness.Room;
        RoomWatchView? view = null;

        await CallAsync(async () =>
        {
            await room.SendComposerToRoomAsync(Sleep(1), Ct);
            await room.SendComposerToRoomAsync(Sleep(2), Ct);
            view = await room.GetWatchViewAsync((PlayerId)WATCHER, Ct);
            await room.SendComposerToRoomAsync(Sleep(3), Ct);
        });

        // The view shows the room as the first two left it: counted in it, the watcher drops
        // them rather than being shown them twice, and keeps the third.
        var publishes = Publishes();
        publishes.Should().HaveCount(2);
        publishes[0].Composers.Should().Equal(Sleep(1), Sleep(2));
        view!.Sequence.Should().Be(publishes[0].Sequence);
        publishes[1].Composers.Should().Equal(Sleep(3));
        publishes[1].Sequence.Should().BeGreaterThan(view.Sequence);
    }

    private static SleepMessageComposer Sleep(int objectId) =>
        new() { ObjectId = objectId, IsSleeping = true };

    private List<RoomOutboundSnapshot> Publishes() => [.. _room.Harness.Fakes.RoomPublishes()];

    /// <summary>A call into the room as Orleans makes it: through the room's call filter.</summary>
    private Task CallAsync(Func<Task> call)
    {
        _room.Harness.Fakes.Handlers["Invoke"] = c =>
            c.Interface == typeof(IIncomingGrainCallContext) ? call() : Fakes.NotHandled;

        return ((IIncomingGrainCallFilter)_room.Harness.Room).Invoke(
            _room.Harness.Fakes.Create<IIncomingGrainCallContext>()
        );
    }
}
