using System.Text.Json.Serialization;

namespace Turbo.Web.Api.Contracts;

/// <summary>
/// A group (<c>GET /api/public/groups/{id}</c>) and, with <c>online</c> and <c>isAdmin</c>, one of
/// a player's (<c>GET /api/public/users/{id}/groups</c>), in the order of Habbo's own answers
/// (2026-12-13). Its id and its room's are their ids as text (inference: this hotel has no
/// unique ids); the colours are six hex digits.
/// </summary>
public sealed record PublicApiGroup(
    string Id,
    string Name,
    string Description,
    string Type,
    string RoomId,
    string BadgeCode,
    string PrimaryColour,
    string SecondaryColour,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Online,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? IsAdmin
);
