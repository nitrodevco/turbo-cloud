namespace Turbo.Web.Api.Contracts;

/// <summary>
/// A group's member (<c>GET /api/public/groups/{id}/members</c>), in the order of Habbo's own
/// answer. <c>memberSince</c> is when the player joined the hotel, not the group: Habbo's named
/// 2004 for a member of a group made in 2011.
/// </summary>
public sealed record PublicApiGroupMember(
    string Gender,
    string Motto,
    string HabboFigure,
    string MemberSince,
    string UniqueId,
    string Name,
    bool Online,
    bool IsAdmin
);
