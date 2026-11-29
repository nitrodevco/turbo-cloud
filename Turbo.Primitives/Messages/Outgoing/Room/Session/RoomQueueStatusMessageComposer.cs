using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Snapshots;

namespace Turbo.Primitives.Messages.Outgoing.Room.Session;

/// <summary>
/// Where the player waits in a full room's line: <c>int flatId</c>, then each set as
/// <c>string name, int target, int laneCount</c> and <c>laneCount</c> times
/// <c>string type, int count</c> (<c>RoomQueueStatusMessageParser</c>). The first set is the one
/// the player waits in; each player gets their own, since the counts are how many wait ahead of
/// them.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record RoomQueueStatusMessageComposer : IComposer
{
    [Id(0)]
    public required RoomId RoomId { get; init; }

    [Id(1)]
    public required ImmutableArray<RoomQueueSetSnapshot> Sets { get; init; }
}
