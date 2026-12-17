namespace Turbo.Primitives.Guilds.Enums;

/// <summary>
/// What a GroupInvitationActionResult answers. The first two are also what the client sends as its
/// answer to an invitation.
/// </summary>
public enum GuildInvitationActionType
{
    Accept = 0,
    Reject = 1,

    /// <summary>The owner or an admin took the invitation back from the members window.</summary>
    Cancel = 2,

    RejectAll = 3,
}
