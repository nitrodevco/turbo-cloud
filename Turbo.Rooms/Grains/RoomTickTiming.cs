using Turbo.Primitives.Rooms;

namespace Turbo.Rooms.Grains;

/// <summary>
/// The timings of one room tick (<see cref="RoomTelemetry"/>): each stage from where the one
/// before it ended, the whole tick, and how many times the room published while it ran. A tick
/// that began while nothing listened for tick timings times nothing.
/// </summary>
internal struct RoomTickTiming
{
    private readonly long _started;
    private readonly long _publishedBefore;
    private long _stageStarted;

    private RoomTickTiming(long started, long publishedBefore)
    {
        _started = started;
        _stageStarted = started;
        _publishedBefore = publishedBefore;
    }

    /// <summary>Starts timing a tick of a room whose last publication is <paramref name="outboundSequence"/>.</summary>
    public static RoomTickTiming Start(long outboundSequence) =>
        new(RoomTelemetry.StartTickTiming(), outboundSequence);

    /// <summary>Records the stage that has just ended, and starts the next one here.</summary>
    public void Lap(string stage, bool dormant) =>
        _stageStarted = RoomTelemetry.RecordTickStage(stage, dormant, _stageStarted);

    /// <summary>Records the whole tick, and how many publications took the room's sequence to <paramref name="outboundSequence"/>.</summary>
    public readonly void Finish(bool dormant, long outboundSequence)
    {
        RoomTelemetry.RecordTickStage(RoomTelemetry.TICK, dormant, _started);
        RoomTelemetry.RecordTickPublications(outboundSequence - _publishedBefore, dormant);
    }
}
