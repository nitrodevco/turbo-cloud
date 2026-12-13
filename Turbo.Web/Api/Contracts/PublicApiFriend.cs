namespace Turbo.Web.Api.Contracts;

/// <summary>A player's friend (<c>GET /api/public/users/{id}/friends</c>), in the order of Habbo's own answer.</summary>
public sealed record PublicApiFriend(
    string Name,
    string Motto,
    bool Online,
    string UniqueId,
    string FigureString
);
