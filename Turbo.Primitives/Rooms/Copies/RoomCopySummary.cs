using System.Collections.Generic;

namespace Turbo.Primitives.Rooms.Copies;

/// <summary>What who wrote the file says of it: <see cref="Notes"/> is what is not in it that the room has.</summary>
public sealed record RoomCopySummary
{
    public IReadOnlyList<string> Notes { get; init; } = [];
}
