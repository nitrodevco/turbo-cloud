using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;

/// <summary>Camera effects for the user's client to play, in order.</summary>
[GenerateSerializer, Immutable]
public sealed record WiredCinematicMessageComposer : IComposer
{
    /// <summary>The client drops what is not for the room it is in.</summary>
    [Id(0)]
    public required RoomId RoomId { get; init; }

    [Id(1)]
    public required ImmutableArray<WiredCinematicOperationSnapshot> Operations { get; init; }
}
