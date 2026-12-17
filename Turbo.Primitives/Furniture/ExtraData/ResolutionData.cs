using System;
using System.Collections.Immutable;

namespace Turbo.Primitives.Furniture.ExtraData;

/// <summary>
/// What an achievement resolution furni offers, under <see cref="SECTION"/> in its definition's
/// extra data. Both are the hotel's to set (Habbo picked the achievements and one date for every
/// furni of a campaign); a definition that names neither offers the first achievements of the
/// catalogue, with <c>Turbo:Achievements:ResolutionDays</c> to reach the level picked.
/// </summary>
public sealed record ResolutionData
{
    public const string SECTION = "achievement_resolution";

    /// <summary>The keys of the achievements offered, in the order they are shown.</summary>
    public ImmutableArray<string> Achievements { get; init; } = [];

    /// <summary>When every resolution of this furni is over, in UTC.</summary>
    public DateTimeOffset? EndsAt { get; init; }
}
