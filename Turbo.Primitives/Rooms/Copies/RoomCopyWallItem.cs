using System.Collections.Generic;

namespace Turbo.Primitives.Rooms.Copies;

/// <summary>A wall furni where it hung.</summary>
public sealed record RoomCopyWallItem
{
    public long Id { get; init; }

    /// <summary>Its furnidata class name, or null when the client's furnidata had not loaded.</summary>
    public string? Name { get; init; }

    public int Sprite { get; init; }

    /// <summary>The client's wall location, <c>:w=3,2 l=9,63 l</c>.</summary>
    public string? Position { get; init; }

    public bool Temporary { get; init; }
    public string? State { get; init; }

    /// <summary>A post-it's note, which the client is sent only when it is opened.</summary>
    public RoomCopySticky? Sticky { get; init; }

    /// <summary>A moodlight's presets, which only its room's owner is sent.</summary>
    public IReadOnlyList<RoomCopyDimmerPreset>? Presets { get; init; }
}
