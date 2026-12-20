using System.Collections.Immutable;

namespace Turbo.Achievements.Content;

/// <summary>
/// One level of an achievement in a pack: what reaching it takes in all, its badge, its score
/// (10 when left out) and what it pays (nothing when left out).
/// </summary>
internal sealed record AchievementContentLevel(
    int? Requirement,
    string? BadgeCode,
    int? Score,
    ImmutableArray<AchievementContentReward>? Rewards
);
