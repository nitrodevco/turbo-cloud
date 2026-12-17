namespace Turbo.Primitives.Guilds.Enums;

/// <summary>
/// How a group invitation request ended, as the client's texts number it
/// (<c>groups.result.&lt;n&gt;</c>, <c>groups.invite_friends.result.&lt;n&gt;</c>).
/// </summary>
public enum GuildInvitationResultType
{
    Success = 0,

    /// <summary>The invitation, or the user invited, is no longer available.</summary>
    Unavailable = 1,

    GroupUnavailable = 2,

    /// <summary>Only the owner and the admins invite and cancel.</summary>
    NotAllowed = 3,

    GroupFull = 4,

    /// <summary>The invited player is in as many groups as they may be.</summary>
    MembershipLimitReached = 5,

    /// <summary>As <see cref="MembershipLimitReached"/>, for a player a club membership would let in more.</summary>
    MembershipAllowanceReached = 6,

    /// <summary>A request the client never sends: an id or page there is not.</summary>
    InvalidRequest = 7,

    /// <summary>Something went wrong here; trying again may help.</summary>
    Failed = 8,

    AlreadyMember = 9,

    /// <summary>Not in a group's homeroom, so there is no group to invite to.</summary>
    UnavailableInRoom = 10,

    /// <summary>The invited player's settings do not allow the invitation.</summary>
    RefusedBySettings = 11,

    AlreadyInvited = 12,

    /// <summary>The invite friends window only invites friends.</summary>
    NotAFriend = 13,

    TooManyInvitations = 14,

    /// <summary>One of the two has blocked the other.</summary>
    BlockedByUser = 15,

    /// <summary>Only the owner invites to a private group.</summary>
    OwnerOnly = 16,
}
