using System;
using System.Collections.Immutable;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Achievements.Enums;

namespace Turbo.Achievements.Content;

/// <summary>
/// An achievement in a plugin's <c>content/achievements.json</c>: a definition
/// (<see cref="AchievementDefinition"/>) without its id and its revision, which are the hotel's
/// to give. Its key is its <c>key</c>. What a pack leaves out has the definition's default: no
/// sub category, order 0, display method 0, source version 1, unit divisor 1, enabled.
/// </summary>
internal sealed record AchievementContentItem(
    string? Key,
    string? Category,
    string? SubCategory,
    int? Order,
    int? DisplayMethod,
    string? Source,
    int? SourceVersion,
    AchievementReducer? Reducer,
    int? UnitDivisor,
    AchievementState? State,
    DateTime? ActiveFromUtc,
    DateTime? ActiveUntilUtc,
    AchievementMatch? Match,
    ImmutableArray<AchievementContentLevel>? Levels
);
