using System.Collections.Immutable;
using Turbo.Primitives.Packs.Enums;

namespace Turbo.Primitives.Packs;

/// <summary>
/// One item of a pack and what an install does with it: the row it is in the hotel (null when
/// it is none), what it names that the hotel lacks, and why it was refused or kept.
/// </summary>
public sealed record PackItemReport(
    string Key,
    PackOutcome Outcome,
    string? TargetId,
    ImmutableArray<string> Missing,
    string? Reason
)
{
    /// <summary>
    /// How the hotel differed from the pack, whichever of the two <see cref="Outcome"/> went
    /// with; null when nothing was staff's to choose.
    /// </summary>
    public PackConflict? Conflict { get; init; }

    /// <summary>
    /// The hotel's value of an item in conflict, as JSON or as what stands for a file; null when
    /// staff deleted its row, which leaves nothing to compare.
    /// </summary>
    public string? HotelValue { get; init; }

    /// <summary>The pack's value beside <see cref="HotelValue"/>, null where that is.</summary>
    public string? PackValue { get; init; }
}
