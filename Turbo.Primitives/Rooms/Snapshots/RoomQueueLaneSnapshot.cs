using Orleans;

namespace Turbo.Primitives.Rooms.Snapshots;

/// <summary>
/// A lane of a queue set: its type (<c>RoomQueueCodes.NORMAL_LANE</c>) and how many wait ahead
/// of the player in it. The client shows the player's place as that count plus one.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record RoomQueueLaneSnapshot
{
    [Id(0)]
    public required string Type { get; init; }

    [Id(1)]
    public required int Ahead { get; init; }
}
