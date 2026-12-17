using System;
using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Achievements.Snapshots;

/// <summary>A resolution furni as it stands in a room: where to answer it, and what its definition offers.</summary>
[GenerateSerializer, Immutable]
public sealed record ResolutionFurniSnapshot
{
    [Id(0)]
    public required RoomId RoomId { get; init; }

    [Id(1)]
    public required RoomObjectId ItemId { get; init; }

    /// <summary>The keys of the achievements it offers; empty when its definition names none.</summary>
    [Id(2)]
    public ImmutableArray<string> Achievements { get; init; } = [];

    /// <summary>When its definition says every resolution is over; null when it does not.</summary>
    [Id(3)]
    public DateTime? EndsAtUtc { get; init; }
}
