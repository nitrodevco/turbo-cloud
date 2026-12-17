namespace Turbo.Primitives.Guilds.Enums;

/// <summary>Where an invitation is made from, which decides what the invited player's settings may refuse.</summary>
public enum GuildInvitationSourceType
{
    /// <summary>The group's invite friends window: friends only, and their settings count.</summary>
    FriendsWindow = 0,

    /// <summary>The info stand of someone in the group's homeroom: their settings do not count.</summary>
    Homeroom = 1,

    /// <summary>The homeroom's wired: neither settings nor blocks count.</summary>
    Wired = 2,
}
