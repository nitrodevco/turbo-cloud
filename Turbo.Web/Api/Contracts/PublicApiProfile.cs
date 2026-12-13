namespace Turbo.Web.Api.Contracts;

/// <summary>A player with everything the public API lists of them (<c>GET /api/public/users/{id}/profile</c>).</summary>
public sealed record PublicApiProfile(
    PublicApiUser User,
    PublicApiGroup[] Groups,
    PublicApiBadge[] Badges,
    PublicApiFriend[] Friends,
    PublicApiRoom[] Rooms
);
