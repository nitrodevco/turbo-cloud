namespace Turbo.Primitives.Guilds.Enums;

/// <summary>
/// Who may invite a player to a group, as the client's "Allow group invites from" menu numbers it.
/// An invitation from the group room the player is in, or from that room's wired, always reaches
/// them (<c>groups.settings.exception</c>).
/// </summary>
public enum GuildInvitationModeType
{
    /// <summary>Anyone on their friends list.</summary>
    Friends = 0,

    /// <summary>Only friends they gave a relationship status (love, smile or skull).</summary>
    RelationshipStatus = 1,

    Nobody = 2,
}
