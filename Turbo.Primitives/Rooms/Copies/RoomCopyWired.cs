using System.Collections.Generic;
using System.Text.Json.Serialization;
using Turbo.Primitives.Rooms.Enums.Wired;

namespace Turbo.Primitives.Rooms.Copies;

/// <summary>
/// A wired box as its editor was sent it. Picked furni are the file's item ids, wall furni
/// negative; the sources are the client's numbers, one for each source slot of the box.
/// </summary>
public sealed record RoomCopyWired
{
    [JsonConverter(typeof(JsonStringEnumConverter<WiredType>))]
    public WiredType Kind { get; init; }

    public IReadOnlyList<int> Ints { get; init; } = [];

    /// <summary>
    /// The effect of a box whose first number is one, where it is the hotel's own it was copied
    /// from: its name in braces (<c>{neon-glow}</c>), in place of that number.
    /// </summary>
    public string? Effect { get; init; }

    public string? Text { get; init; }
    public IReadOnlyList<long> Furni { get; init; } = [];
    public IReadOnlyList<long> Furni2 { get; init; } = [];

    /// <summary>The variables it names: a built-in one by the client's fixed id, the room's own by an id <see cref="RoomCopy.Variables"/> names.</summary>
    public IReadOnlyList<string> Variables { get; init; } = [];

    public IReadOnlyList<int> FurniSources { get; init; } = [];
    public IReadOnlyList<int> UserSources { get; init; } = [];

    /// <summary>An effect's delay, in pulses of half a second; null on any other box.</summary>
    public int? Delay { get; init; }

    /// <summary>A condition's "all" or "any"; null on any other box.</summary>
    public int? Quantifier { get; init; }

    /// <summary>A selector's "filter the selection so far"; null on any other box.</summary>
    public bool? IsFilter { get; init; }

    /// <summary>A selector's "everything else instead"; null on a box without it.</summary>
    public bool? IsInvert { get; init; }
}
