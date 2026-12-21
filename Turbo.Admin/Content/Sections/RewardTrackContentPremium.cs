namespace Turbo.Admin.Content.Sections;

/// <summary>
/// A track's premium in a pack: what task points are multiplied by for its owner (1 when left
/// out), the points given at purchase and what it costs (0 when left out).
/// </summary>
internal sealed record RewardTrackContentPremium(
    double? TaskPointsBoost,
    int? InstantPoints,
    int? CostCredits,
    int? CostDiamonds
);
