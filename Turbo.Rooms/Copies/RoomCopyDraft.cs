using System.Collections.Generic;
using System.Collections.Immutable;
using Turbo.Primitives.Rooms.Copies;

namespace Turbo.Rooms.Copies;

/// <summary>A copy read against this hotel: what can be built of it, and what cannot.</summary>
internal sealed record RoomCopyDraft
{
    public required RoomCopyRoom Room { get; init; }
    public required RoomCopyModel Model { get; init; }
    public required RoomCopyPaint Paint { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required RoomCopyFloorPlan FloorPlan { get; init; }
    public required IReadOnlyList<RoomCopyDraftFurni> Furni { get; init; }

    /// <summary>How the copy's wall places are recounted here; <see cref="Furni"/> already are.</summary>
    public required RoomCopyWallScale WallScale { get; init; }
    public required IReadOnlyList<RoomCopyBot> Bots { get; init; }
    public required IReadOnlyList<RoomCopyPet> Pets { get; init; }
    public required IReadOnlyList<RoomCopyVariable> Variables { get; init; }
    public required ImmutableArray<RoomCopyMissingFurni> Missing { get; init; }

    /// <summary>The clothing, effects and pets it names that the hotel has not (<see cref="RoomCopyNumbers"/>).</summary>
    public required ImmutableArray<string> MissingContent { get; init; }
    public required RoomCopyNotes Notes { get; init; }
}
