namespace Turbo.Primitives.Guilds.Enums;

/// <summary>
/// What the viewer is to a group in the groups window (<c>groups.role.&lt;n&gt;</c>). Not the
/// numbers of <see cref="GuildMemberRank"/>, nor of <see cref="RoomGuildStandingType"/>.
/// </summary>
public enum GuildOverviewRoleType
{
    None = 0,
    Member = 1,
    Admin = 2,
    Owner = 3,
}

public static class GuildOverviewRoles
{
    /// <summary>The role of a member of the given rank; a request or a block is none.</summary>
    public static GuildOverviewRoleType FromRank(GuildMemberRank? rank) =>
        rank switch
        {
            GuildMemberRank.Owner => GuildOverviewRoleType.Owner,
            GuildMemberRank.Admin => GuildOverviewRoleType.Admin,
            GuildMemberRank.Member => GuildOverviewRoleType.Member,
            _ => GuildOverviewRoleType.None,
        };
}
