namespace Turbo.Web.Api.Contracts;

/// <summary>An achievement and what each of its levels asks (<c>GET /api/public/achievements</c>).</summary>
public sealed record PublicApiAchievementLevels(
    PublicApiAchievement Achievement,
    PublicApiLevelRequirement[] LevelRequirements
);
