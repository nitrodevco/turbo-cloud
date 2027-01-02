namespace Turbo.Primitives.Packs;

/// <summary>
/// One row of the hotel as a pack would hold it: the key a pack names it by, the id the hotel
/// knows it by, and its value in the shape of a <see cref="ContentItem"/> (empty for a row of a
/// section that never updates, as a room: it is written out only as a pack is made).
/// </summary>
public sealed record ContentRow(string Key, string TargetId, string Value)
{
    /// <summary>What staff know the row by, where its value does not say (a room's has none).</summary>
    public string? Name { get; init; }
}
