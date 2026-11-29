using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Orleans.Runtime;
using Orleans.Streams;
using Turbo.Primitives.Messages.Outgoing.Room.Session;
using Turbo.Primitives.Messages.Outgoing.Turbo;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Watching;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Players;

/// <summary>
/// A player in a full room's line, on their presence (docs/room-queue.md). A spectator takes the
/// room's stream as a watch does, and is shown the room's view before any of its publishes and
/// none twice, as they are, with no envelope; they stay outside the room (no active room, the
/// directory never told). Walking in from watching keeps that stream as their room's. The room
/// letting them go from its line ends the watch and tells the client, and a session that ends or
/// a place given to someone who moved on is handed back to the room.
/// </summary>
public sealed class PresenceRoomQueueTests
{
    private static readonly RoomId ROOM = RoomId.Parse(9);
    private static readonly PlayerId OWNER = (PlayerId)2;

    private readonly SessionHarness _hotel = new();
    private readonly List<TestHandle> _subscriptions = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public PresenceRoomQueueTests()
    {
        // The room stream comes from a keyed provider; the fakes' own service provider has no keys.
        var fakes = _hotel.Fakes;
        var services = new ServiceCollection()
            .AddKeyedSingleton(
                OrleansStreamProviders.ROOM_STREAM_PROVIDER,
                fakes.Create<IStreamProvider>()
            )
            .BuildServiceProvider();
        fakes.Handlers["get_ActivationServices"] = _ => services;
        fakes.Handlers["GetStream"] = _ => fakes.Create<IAsyncStream<RoomOutboundSnapshot>>();
        fakes.Handlers["GetAllSubscriptionHandles"] = _ =>
            Task.FromResult<IList<StreamSubscriptionHandle<RoomOutboundSnapshot>>>([]);
        fakes.Handlers["SubscribeAsync"] = _ =>
        {
            var handle = new TestHandle();

            _subscriptions.Add(handle);

            return Task.FromResult<StreamSubscriptionHandle<RoomOutboundSnapshot>>(handle);
        };
        fakes.Handlers[nameof(IRoomGrain.GetSpectatorViewAsync)] = _ =>
            Task.FromResult<RoomWatchView?>(
                new RoomWatchView { Sequence = _published, Composers = [] }
            );
    }

    [Fact]
    public Task A_spectator_is_shown_the_room_then_only_what_it_published_after_and_stays_outside_it() =>
        SessionHarness.InTurns(async () =>
        {
            var key = await LogInAsync();
            IComposer[] view = [Core(), Core()];
            var next = Core();

            await QueueAsync();
            // A publish the view already shows is still on its way when the view arrives.
            ViewIs(_published + 1, view);

            await _hotel.PresenceGrain.SpectateRoomAsync(ROOM, Ct);
            await PublishAsync(Core());
            await PublishAsync(next);
            await _hotel.WhenPresenceIdleAsync();

            _hotel.Received(key).Should().Equal([.. view, next], ReferenceEquals);
            (await _hotel.PresenceGrain.GetActiveRoomAsync(Ct)).RoomId.Value.Should().Be(-1);
            _hotel.Fakes.Log.Of("AddPlayerToRoomAsync").Should().BeEmpty("they are no visitor");
        });

    [Fact]
    public Task Walking_in_from_watching_keeps_the_rooms_stream_as_the_players_room() =>
        SessionHarness.InTurns(async () =>
        {
            var key = await LogInAsync();

            await QueueAsync();
            await _hotel.PresenceGrain.SpectateRoomAsync(ROOM, Ct);
            await _hotel.PresenceGrain.EnterQueuedRoomAsync(ROOM, OWNER, Ct);

            _subscriptions.Should().ContainSingle("the stream they watched through goes on");
            _subscriptions[0].Unsubscribed.Should().BeFalse();
            (await _hotel.PresenceGrain.GetActiveRoomAsync(Ct)).RoomId.Should().Be(ROOM);
            _hotel
                .Fakes.Log.Of(nameof(IRoomGrain.CreateAvatarFromPlayerAsync))
                .Should()
                .ContainSingle();
            (await _hotel.PresenceGrain.GetPendingRoomAsync(Ct))
                .State.Should()
                .Be(RoomEntryState.None);

            var inside = Core();

            await PublishAsync(inside);
            await _hotel.WhenPresenceIdleAsync();
            _hotel.Received(key).Should().Contain(inside);
        });

    [Fact]
    public Task A_place_given_to_a_player_who_moved_on_goes_back_to_the_room() =>
        SessionHarness.InTurns(async () =>
        {
            await LogInAsync();

            await _hotel.PresenceGrain.EnterQueuedRoomAsync(ROOM, OWNER, Ct);

            LeftQueueOf().Should().Equal(ROOM);
            _hotel.Fakes.Log.Of(nameof(IRoomGrain.CreateAvatarFromPlayerAsync)).Should().BeEmpty();
        });

    [Fact]
    public Task A_waiter_the_room_refuses_is_told_the_lines_error_and_stops_watching() =>
        SessionHarness.InTurns(async () =>
        {
            var key = await LogInAsync();

            await QueueAsync();
            await _hotel.PresenceGrain.SpectateRoomAsync(ROOM, Ct);

            // Another room's line is not theirs.
            await _hotel.PresenceGrain.OnLeftRoomQueueAsync(RoomId.Parse(10), true, Ct);
            _hotel.Presence._state.Spectating.Should().NotBeNull();

            await _hotel.PresenceGrain.OnLeftRoomQueueAsync(ROOM, true, Ct);
            await _hotel.WhenPresenceIdleAsync();

            var refusal = _hotel
                .Received(key)
                .OfType<CantConnectMessageComposer>()
                .Should()
                .ContainSingle()
                .Subject;

            refusal.ErrorType.Should().Be(RoomConnectionErrorType.EnterQueue);
            refusal.AdditionalInfo.Should().Be(RoomQueueCodes.GENERIC);
            _hotel.Presence._state.Spectating.Should().BeNull();
            _subscriptions.Should().ContainSingle().Which.Unsubscribed.Should().BeTrue();
            (await _hotel.PresenceGrain.GetPendingRoomAsync(Ct))
                .State.Should()
                .Be(RoomEntryState.None);
        });

    [Fact]
    public Task A_room_that_closes_on_its_line_closes_the_waiters_connection() =>
        SessionHarness.InTurns(async () =>
        {
            var key = await LogInAsync();

            await QueueAsync();
            await _hotel.PresenceGrain.OnLeftRoomQueueAsync(ROOM, false, Ct);
            await _hotel.WhenPresenceIdleAsync();

            _hotel
                .Received(key)
                .Should()
                .ContainSingle()
                .Which.Should()
                .BeOfType<CloseConnectionMessageComposer>();
        });

    [Fact]
    public Task A_waiter_whose_session_ends_leaves_the_line() =>
        SessionHarness.InTurns(async () =>
        {
            var key = await LogInAsync();

            await QueueAsync();
            await _hotel.PresenceGrain.SpectateRoomAsync(ROOM, Ct);
            await _hotel.Gateway.RemoveSessionAsync(key, Ct);

            LeftQueueOf().Should().Equal(ROOM);
            _subscriptions.Should().ContainSingle().Which.Unsubscribed.Should().BeTrue();
        });

    private async Task<SessionKey> LogInAsync()
    {
        var session = _hotel.NewSession(_sessions++);
        var key = session.SessionKey;

        await _hotel.Gateway.AddSessionAsync(key, session);
        await _hotel.Gateway.AddSessionToPlayerAsync(key, SessionHarness.PlayerId);

        return key;
    }

    private int _sessions = 1;

    // As RoomService puts a player in the line: the pending entry names the room.
    private Task QueueAsync() =>
        _hotel.PresenceGrain.SetPendingRoomAsync(ROOM, RoomEntryState.Queued, Ct);

    // The room's publishes so far, numbered as the room numbers them.
    private long _published;

    private Task PublishAsync(params IComposer[] composers) =>
        ((IAsyncObserver<RoomOutboundSnapshot>)_hotel.Presence).OnNextAsync(
            new RoomOutboundSnapshot
            {
                RoomId = ROOM,
                Composers = [.. composers],
                Sequence = ++_published,
            }
        );

    private void ViewIs(long sequence, params IComposer[] composers) =>
        _hotel.Fakes.Handlers[nameof(IRoomGrain.GetSpectatorViewAsync)] = _ =>
            Task.FromResult<RoomWatchView?>(
                new RoomWatchView { Sequence = sequence, Composers = [.. composers] }
            );

    private IEnumerable<RoomId> LeftQueueOf() =>
        _hotel
            .Fakes.Log.Of(nameof(IRoomGrain.LeaveQueueAsync))
            .Select(x => RoomId.Parse(Convert.ToInt32(x.Key)));

    // A packet with nothing the presence looks into: only which instance reaches the session.
    private static IComposer Core() => new TurboServerCapabilitiesMessage { Capabilities = [] };

    /// <summary>A stream subscription that only says whether it was let go.</summary>
    private sealed class TestHandle : StreamSubscriptionHandle<RoomOutboundSnapshot>
    {
        public bool Unsubscribed { get; private set; }

        public override StreamId StreamId => StreamId.Create("test", "room");

        public override string ProviderName => OrleansStreamProviders.ROOM_STREAM_PROVIDER;

        public override Guid HandleId { get; } = Guid.NewGuid();

        public override Task UnsubscribeAsync()
        {
            Unsubscribed = true;

            return Task.CompletedTask;
        }

        public override Task<StreamSubscriptionHandle<RoomOutboundSnapshot>> ResumeAsync(
            IAsyncObserver<RoomOutboundSnapshot> observer,
            StreamSequenceToken? token = null
        ) => Task.FromResult<StreamSubscriptionHandle<RoomOutboundSnapshot>>(this);

        public override Task<StreamSubscriptionHandle<RoomOutboundSnapshot>> ResumeAsync(
            IAsyncBatchObserver<RoomOutboundSnapshot> observer,
            StreamSequenceToken? token = null
        ) => Task.FromResult<StreamSubscriptionHandle<RoomOutboundSnapshot>>(this);

        public override bool Equals(StreamSubscriptionHandle<RoomOutboundSnapshot>? other) =>
            ReferenceEquals(this, other);
    }
}
