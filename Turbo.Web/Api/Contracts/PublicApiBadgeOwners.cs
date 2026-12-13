namespace Turbo.Web.Api.Contracts;

/// <summary>How many players have a badge, and the hotel's texts for it (<c>GET /api/public/badge/owners/{badgeCode}</c>).</summary>
public sealed record PublicApiBadgeOwners(int OwnerCount, string Name, string Description);
