using System.Collections.Generic;

namespace Turbo.Primitives.Rooms.Copies;

/// <summary>
/// A variable the room's own boxes make. <see cref="Id"/> is what the boxes that use it name it
/// by; here it becomes the id of the box that makes it, found by <see cref="Name"/>.
/// </summary>
public sealed record RoomCopyVariable
{
    public string? Id { get; init; }
    public string? Name { get; init; }
    public int Target { get; init; }
    public int Availability { get; init; }

    /// <summary>What the room and its furni hold in it, for one kept when the room unloads. Never what players hold.</summary>
    public IReadOnlyList<RoomCopyVariableValue> Values { get; init; } = [];
}
