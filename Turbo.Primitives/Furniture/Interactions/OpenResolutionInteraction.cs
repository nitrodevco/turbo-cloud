using Orleans;

namespace Turbo.Primitives.Furniture.Interactions;

/// <summary>Open a resolution furni, or pick the achievement it stands for.</summary>
[GenerateSerializer, Immutable]
public sealed record OpenResolutionInteraction : FurnitureInteraction
{
    /// <summary>The achievement picked; 0 to be shown the ones to pick from, or the one it runs.</summary>
    [Id(0)]
    public required int AchievementId { get; init; }
}
