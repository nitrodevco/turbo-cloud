using System.Collections.Generic;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Primitives.Rooms.Copies;

/// <summary>A floor furni's state in the shape the client was sent it: <see cref="Kind"/> says which of the rest is filled.</summary>
public sealed record RoomCopyStuffData
{
    public RoomCopyStuffKind Kind { get; init; }
    public string? Value { get; init; }
    public IReadOnlyDictionary<string, string?> Map { get; init; } =
        new Dictionary<string, string?>();
    public IReadOnlyList<string?> Strings { get; init; } = [];
    public IReadOnlyList<int> Numbers { get; init; } = [];
    public int Result { get; init; }
    public int ScoreType { get; init; }
    public int ClearType { get; init; }
    public int Hits { get; init; }
    public int Target { get; init; }

    /// <summary>Its number in a limited edition; 0 for any other furni.</summary>
    public int LimitedNumber { get; init; }
}
