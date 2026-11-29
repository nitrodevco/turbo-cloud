using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Primitives.Rooms.Snapshots;

/// <summary>
/// One way to wait in a full room's line, as <c>RoomQueueStatus</c> carries it: what it is
/// (<see cref="Target"/>) and how many wait ahead of the player in each of its lanes. The first
/// set of the message is the one the player waits in.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record RoomQueueSetSnapshot
{
    /// <summary>The set's name, which the client never reads (<c>RoomQueueCodes</c>).</summary>
    [Id(0)]
    public required string Name { get; init; }

    [Id(1)]
    public required RoomQueueTargetType Target { get; init; }

    [Id(2)]
    public required ImmutableArray<RoomQueueLaneSnapshot> Lanes { get; init; }
}
