using System.Collections.Immutable;
using Turbo.Primitives.Packs;

namespace Turbo.Primitives.Rooms.Copies;

/// <summary>What building a room from a copy would make, and what it would leave out or change.</summary>
public sealed record RoomCopyPlan
{
    public required string Name { get; init; }
    public required string Description { get; init; }

    /// <summary>The player who owned the room it was copied from.</summary>
    public required string CopiedFrom { get; init; }

    /// <summary>The hotel model the room is made on, or null when it gets a plan of its own.</summary>
    public required string? Model { get; init; }

    public required int Width { get; init; }
    public required int Length { get; init; }
    public required int FloorItems { get; init; }
    public required int WallItems { get; init; }

    /// <summary>Of <see cref="FloorItems"/>, the wired boxes that come with their settings.</summary>
    public required int WiredBoxes { get; init; }

    public required int Bots { get; init; }
    public required int Pets { get; init; }
    public required ImmutableArray<RoomCopyMissingFurni> Missing { get; init; }

    /// <summary>
    /// The clothing, effects and pets of another hotel's own that it names and this hotel has
    /// not, as <see cref="ContentNames"/> names each. The room is built without them.
    /// </summary>
    public ImmutableArray<string> MissingContent { get; init; } = [];
    public required ImmutableArray<RoomCopyNote> Notes { get; init; }
}
