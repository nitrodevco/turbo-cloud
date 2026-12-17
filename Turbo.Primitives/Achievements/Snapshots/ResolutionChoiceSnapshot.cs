using Orleans;
using Turbo.Primitives.Achievements.Enums;

namespace Turbo.Primitives.Achievements.Snapshots;

/// <summary>One achievement a resolution furni offers, as the client's <c>AchievementResolutionData</c> reads it.</summary>
[GenerateSerializer, Immutable]
public sealed record ResolutionChoiceSnapshot
{
    [Id(0)]
    public required int AchievementId { get; init; }

    /// <summary>The level the player has.</summary>
    [Id(1)]
    public required int Level { get; init; }

    /// <summary>The badge of <see cref="RequiredLevel"/>.</summary>
    [Id(2)]
    public required string BadgeCode { get; init; }

    /// <summary>The level to reach.</summary>
    [Id(3)]
    public required int RequiredLevel { get; init; }

    [Id(4)]
    public required ResolutionChoiceState State { get; init; }
}
