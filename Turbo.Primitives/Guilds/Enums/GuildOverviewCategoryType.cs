namespace Turbo.Primitives.Guilds.Enums;

/// <summary>The lists of the client's groups window (<c>groups.list.&lt;n&gt;</c>).</summary>
public enum GuildOverviewCategoryType
{
    /// <summary>Every group the player is in.</summary>
    All = 0,

    Owned = 1,

    /// <summary>Groups the player is an admin of, but does not own.</summary>
    Administrated = 2,

    /// <summary>The player's open invitations.</summary>
    Invitations = 3,

    /// <summary>Groups that have been growing lately.</summary>
    Trending = 4,

    New = 5,
}
