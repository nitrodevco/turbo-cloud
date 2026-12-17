using System.Text.Json.Nodes;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Rooms.Copies;

namespace Turbo.Rooms.Copies;

/// <summary>A furni of a copy this hotel has, with the part of its extra data that names no other furni.</summary>
internal sealed record RoomCopyDraftFurni
{
    /// <summary>What the copy's wired names it by: its item id, a wall furni's negative.</summary>
    public required long CopyId { get; init; }

    public required FurnitureDefinitionSnapshot Definition { get; init; }

    /// <summary>The logic the room will run it on (<c>RoomObjectLogics.Resolve</c>).</summary>
    public required string Logic { get; init; }

    public required RoomPosition Position { get; init; }

    /// <summary>The state it stood in, for a wired box that remembers it.</summary>
    public required int State { get; init; }

    public required JsonObject Sections { get; init; }

    /// <summary>The floor furni as copied; null for a wall furni, which no link or wired setting is on.</summary>
    public RoomCopyFloorItem? Floor { get; init; }
}
