using System.Diagnostics;
using System.Diagnostics.Metrics;
using Turbo.Primitives.Messages.Outgoing.Room.Action;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

[CollectionDefinition("Room telemetry", DisableParallelization = true)]
public class RoomTelemetryCollection { }

[Collection("Room telemetry")]
public class RoomTelemetryTests
{
    [Fact]
    public async Task DirectEntry_DeniedByRoomServiceKeepsProtocolOrderAndNestsAccessSpans()
    {
        var harness = new PacketHarness().WithRoomsExisting();
        var activities = new List<Activity>();
        using var listener = Listen(activities);
        harness.Fakes.Handlers["GetPendingRoomAsync"] = _ =>
            Task.FromResult(
                new Turbo.Primitives.Rooms.Snapshots.RoomPendingSnapshot
                {
                    RoomId = -1,
                    State = RoomEntryState.None,
                }
            );
        harness.Fakes.Handlers["GetPendingRoomEntryAsync"] = _ =>
            Task.FromResult(Turbo.Primitives.Rooms.Snapshots.RoomEntrySnapshot.Default);
        harness.Fakes.Handlers["CheckEntryAccessAsync"] = _ =>
            Task.FromResult(RoomEntryAccessType.Closed);

        var packets = await harness.SendAsync(
            PacketHarness.Incoming("OpenFlatConnectionMessageEvent"),
            PacketHarness.Payload(w => w.Int(42).String("private-password").Int(-1))
        );

        Assert.Equal(
            [
                PacketHarness.Outgoing("OpenConnectionMessageComposer"),
                PacketHarness.Outgoing("CantConnectMessageComposer"),
                PacketHarness.Outgoing("CloseConnectionMessageComposer"),
            ],
            packets.Select(packet => (int)packet.Header)
        );
        var direct = Assert.Single(activities, activity =>
            activity.OperationName == RoomTelemetry.DIRECT_ENTRY
        );
        Assert.DoesNotContain(activities, activity =>
            activity.OperationName == RoomTelemetry.ACTIVATE
        );
        var access = Assert.Single(activities, activity =>
            activity.OperationName == RoomTelemetry.ACCESS
        );
        Assert.Equal(direct.TraceId, access.TraceId);
        Assert.Equal(direct.SpanId, access.ParentSpanId);
    }

    [Fact]
    public async Task DirectEntry_WhenAccessIsCanceledRethrowsAndMarksCanceled()
    {
        var harness = new PacketHarness().WithRoomsExisting();
        var activities = new List<Activity>();
        using var listener = Listen(activities);
        harness.Fakes.Handlers["GetPendingRoomAsync"] = _ =>
            Task.FromResult(
                new Turbo.Primitives.Rooms.Snapshots.RoomPendingSnapshot
                {
                    RoomId = -1,
                    State = RoomEntryState.None,
                }
            );
        harness.Fakes.Handlers["GetPendingRoomEntryAsync"] = _ =>
            Task.FromResult(Turbo.Primitives.Rooms.Snapshots.RoomEntrySnapshot.Default);
        harness.Fakes.Handlers["CheckEntryAccessAsync"] = _ =>
            Task.FromCanceled<RoomEntryAccessType>(new CancellationToken(canceled: true));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            harness.SendAsync(
                PacketHarness.Incoming("OpenFlatConnectionMessageEvent"),
                PacketHarness.Payload(w => w.Int(42).String("password").Int(-1))
            )
        );

        Assert.Equal(
            "canceled",
            Assert
                .Single(activities, a => a.OperationName == RoomTelemetry.ACCESS)
                .GetTagItem("operation.outcome")
        );
        Assert.Equal(
            "canceled",
            Assert
                .Single(activities, a => a.OperationName == RoomTelemetry.DIRECT_ENTRY)
                .GetTagItem("operation.outcome")
        );
    }

    [Fact]
    public async Task MeasureAsync_RecordsLowCardinalityOutcomeAndRethrowsWithoutMessageTag()
    {
        var activities = new List<Activity>();
        var measurements = new List<(double Value, KeyValuePair<string, object?>[] Tags)>();
        using var activityListener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == RoomTelemetry.SOURCE_NAME,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) =>
                ActivitySamplingResult.AllData,
            ActivityStopped = activities.Add,
        };
        ActivitySource.AddActivityListener(activityListener);
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == RoomTelemetry.SOURCE_NAME)
                listener.EnableMeasurementEvents(instrument);
        };
        meterListener.SetMeasurementEventCallback<double>(
            (_, value, tags, _) => measurements.Add((value, tags.ToArray()))
        );
        meterListener.Start();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RoomTelemetry.MeasureAsync("test.failure", (RoomId)987654, () =>
                Task.FromException(new InvalidOperationException("secret password"))
            )
        );

        Assert.Equal("secret password", exception.Message);
        var activity = Assert.Single(activities);
        Assert.Equal("error", activity.GetTagItem("operation.outcome"));
        Assert.Equal(typeof(InvalidOperationException).FullName, activity.GetTagItem("error.type"));
        Assert.DoesNotContain(activity.TagObjects, tag =>
            tag.Value?.ToString()?.Contains("secret password") == true
        );
        var measurement = Assert.Single(measurements);
        Assert.Equal(
            new Dictionary<string, object?> { ["stage"] = "test.failure", ["outcome"] = "error" },
            measurement.Tags.ToDictionary(tag => tag.Key, tag => tag.Value)
        );
    }

    [Fact]
    public void RecordStreamDelivery_IgnoresLegacyAndFutureTimesAndRecordsPastTime()
    {
        var measurements = new List<double>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Name == RoomTelemetry.STREAM_DELAY_NAME)
                meterListener.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<double>((_, value, _, _) => measurements.Add(value));
        listener.Start();

        RoomTelemetry.RecordStreamDelivery(0);
        RoomTelemetry.RecordStreamDelivery(-1);
        RoomTelemetry.RecordStreamDelivery(DateTime.UtcNow.AddMinutes(1).Ticks);
        RoomTelemetry.RecordStreamDelivery(DateTime.UtcNow.AddSeconds(-1).Ticks);

        var delay = Assert.Single(measurements);
        Assert.True(delay >= 0.9);
    }

    [Fact]
    public async Task Tick_OfARoomWithSomeoneInItTimesEveryStageItRunsAndTheWholeTick()
    {
        var room = new WiredRoom(8, 8);
        room.Enter(1, 3, 3);
        // A tick on the avatar boundary, when the pets and bots decide too.
        room.Harness.State.NextAvatarBoundaryMs = room.Harness.NowMs();
        using var ticks = new TickMeasurements();

        await room.Harness.Room.ProcessRoomTickAsync(Ct);

        Assert.Equal(
            [
                RoomTelemetry.TICK_LOGICS,
                RoomTelemetry.TICK_PETS,
                RoomTelemetry.TICK_BOTS,
                RoomTelemetry.TICK_AVATARS,
                RoomTelemetry.TICK_WIRED,
                RoomTelemetry.TICK_VARIABLE_FX,
                RoomTelemetry.TICK_LEADERBOARDS,
                RoomTelemetry.TICK_ROLLERS,
                RoomTelemetry.TICK_TIMERS,
                RoomTelemetry.TICK_HELD_PLACES,
                RoomTelemetry.TICK_RAISED_WIRED,
                RoomTelemetry.TICK_TILES,
                RoomTelemetry.TICK_PERSISTENCE,
                RoomTelemetry.TICK,
            ],
            ticks.Stages.Select(x => x.Stage)
        );
        Assert.All(ticks.Stages, x => Assert.False(x.Dormant));
        Assert.All(ticks.Stages, x => Assert.True(x.Seconds >= 0));
        // The stages follow one another, so none of them takes longer than the whole tick.
        Assert.All(ticks.Stages, x => Assert.True(x.Seconds <= ticks.Stages[^1].Seconds));
    }

    [Fact]
    public async Task Tick_OfAnEmptyRoomTimesOnlyWhatADormantRoomRuns()
    {
        var room = new WiredRoom(8, 8);
        using var ticks = new TickMeasurements();

        await room.Harness.Room.ProcessRoomTickAsync(Ct);

        Assert.Equal(
            [
                RoomTelemetry.TICK_LOGICS,
                RoomTelemetry.TICK_WIRED,
                RoomTelemetry.TICK_TIMERS,
                RoomTelemetry.TICK_HELD_PLACES,
                RoomTelemetry.TICK_RAISED_WIRED,
                RoomTelemetry.TICK_TILES,
                RoomTelemetry.TICK_PERSISTENCE,
                RoomTelemetry.TICK,
            ],
            ticks.Stages.Select(x => x.Stage)
        );
        Assert.All(ticks.Stages, x => Assert.True(x.Dormant));
        Assert.Equal((0L, true), Assert.Single(ticks.Publications));
    }

    [Fact]
    public async Task Tick_CountsEachPublicationItMadeToTheRoom()
    {
        var room = new WiredRoom(8, 8);
        room.Enter(1, 3, 3);
        var grain = room.Harness.Room;
        // A furni timer that tells everyone something, then everyone but one player: the tick's
        // sends to everyone go out together, and the other is a stream item of its own.
        grain.TimerSystem.Schedule((RoomObjectId)10, 0, async ct =>
        {
            await grain.SendComposerToRoomAsync(
                new SleepMessageComposer { ObjectId = 1, IsSleeping = true },
                ct
            );
            await grain.SendComposerToRoomExceptAsync(
                new SleepMessageComposer { ObjectId = 1, IsSleeping = true },
                [(PlayerId)101],
                ct
            );
        });
        var publishedBefore = room.Harness.Fakes.RoomPublishes().Count();
        using var ticks = new TickMeasurements();

        await grain.ProcessRoomTickAsync(Ct);

        var published = room.Harness.Fakes.RoomPublishes().Count() - publishedBefore;
        Assert.Equal(2, published);
        Assert.Equal(((long)published, false), Assert.Single(ticks.Publications));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>What the room ticks record while it is alive: each stage's time, and each tick's publications.</summary>
    private sealed class TickMeasurements : IDisposable
    {
        private readonly MeterListener _listener = new();

        public List<(string Stage, bool Dormant, double Seconds)> Stages { get; } = [];

        public List<(long Count, bool Dormant)> Publications { get; } = [];

        public TickMeasurements()
        {
            _listener.InstrumentPublished = (instrument, listener) =>
            {
                if (
                    instrument.Name
                    is RoomTelemetry.TICK_DURATION_NAME
                        or RoomTelemetry.TICK_PUBLICATIONS_NAME
                )
                    listener.EnableMeasurementEvents(instrument);
            };
            _listener.SetMeasurementEventCallback<double>(
                (_, value, tags, _) =>
                    Stages.Add((Tag<string>(tags, "stage"), Dormant(tags), value))
            );
            _listener.SetMeasurementEventCallback<long>(
                (_, value, tags, _) => Publications.Add((value, Dormant(tags)))
            );
            _listener.Start();
        }

        public void Dispose() => _listener.Dispose();

        private static bool Dormant(ReadOnlySpan<KeyValuePair<string, object?>> tags) =>
            Tag<bool>(tags, "dormant");

        private static T Tag<T>(ReadOnlySpan<KeyValuePair<string, object?>> tags, string key)
        {
            foreach (var tag in tags)
            {
                if (tag.Key == key)
                    return (T)tag.Value!;
            }

            throw new InvalidOperationException($"The measurement has no {key} tag.");
        }
    }

    private static ActivityListener Listen(List<Activity> activities)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == RoomTelemetry.SOURCE_NAME,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) =>
                ActivitySamplingResult.AllData,
            ActivityStopped = activities.Add,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }
}
