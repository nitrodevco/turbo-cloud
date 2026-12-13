namespace Turbo.Web.Api.Contracts;

/// <summary>A badge a player has (<c>GET /api/public/users/{id}/badges</c>), with the hotel's texts for it.</summary>
public sealed record PublicApiBadge(string Code, string Name, string Description);
