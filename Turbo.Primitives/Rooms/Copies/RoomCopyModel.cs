using System.Collections.Generic;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Primitives.Rooms.Copies;

/// <summary>The floor plan (<see cref="Map"/>, one string a row: <c>x</c> a hole, 0-9 then a-z a height), the door and the walls.</summary>
public sealed record RoomCopyModel
{
    /// <summary>The model the room was made from; its plan may have been redrawn since.</summary>
    public string? Name { get; init; }

    public IReadOnlyList<string> Map { get; init; } = [];
    public int DoorX { get; init; }
    public int DoorY { get; init; }
    public int DoorDirection { get; init; }

    /// <summary>-1 when the walls are as high as the plan makes them.</summary>
    public int WallHeight { get; init; } = -1;

    public bool HideWalls { get; init; }
    public int WallThickness { get; init; }
    public int FloorThickness { get; init; }

    /// <summary>
    /// What the wall furni's places count their <c>l=</c> offsets in: the scale the room's floor plan
    /// was sent with (FloorHeightMap's first boolean, 32 when it is set), which Habbo sets for some
    /// rooms and not others. The same offset lies twice as far along at 32 as at 64. Null for a copy
    /// that does not say, which counts in 64.
    /// </summary>
    public RoomScaleType? WallScale { get; init; }
}
