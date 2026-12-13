namespace Turbo.Web.Api.Contracts;

/// <summary>
/// A player's standing in an achievement (<c>GET /api/public/achievements/{id}</c>): the level
/// they have reached (0 for none yet) and what they have counted towards it in all.
/// </summary>
public sealed record PublicApiPlayerAchievement(
    PublicApiAchievement Achievement,
    int Level,
    long Score
);
