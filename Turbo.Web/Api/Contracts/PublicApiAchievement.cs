using System.Text.Json.Serialization;

namespace Turbo.Web.Api.Contracts;

/// <summary>
/// An achievement as the public API names it (<c>GET /api/public/achievements</c>). The hotel
/// keeps no day an achievement was made on, so <c>creationTime</c> is its first active day when it
/// has one and is left out otherwise.
/// </summary>
public sealed record PublicApiAchievement(
    int Id,
    string Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CreationTime,
    string State,
    string Category
);
