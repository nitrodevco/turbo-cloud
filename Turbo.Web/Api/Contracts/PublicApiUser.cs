using System.Text.Json.Serialization;

namespace Turbo.Web.Api.Contracts;

/// <summary>
/// A player as the public API shows them (Habbo's OpenAPI document, <c>GET /api/public/users</c>),
/// in the order of Habbo's own answer (2026-12-13). A hidden profile keeps only its id, name,
/// look, motto, a null <c>memberSince</c>, <c>profileVisible</c> false and no worn badges, as
/// Habbo's does; the rest is left out. This hotel has no unique ids, so a player's is their id
/// (inference).
/// </summary>
public sealed record PublicApiUser(
    string UniqueId,
    string Name,
    string FigureString,
    string Motto,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Online,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LastAccessTime,
    string? MemberSince,
    bool ProfileVisible,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CurrentLevel,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        int? CurrentLevelCompletePercent,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TotalExperience,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? StarGemCount,
    PublicApiSelectedBadge[] SelectedBadges
);
