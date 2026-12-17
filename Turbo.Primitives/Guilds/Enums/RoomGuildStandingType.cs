namespace Turbo.Primitives.Guilds.Enums;

/// <summary>
/// What a user is to the group whose homeroom they are in, as the int that ends a user in
/// <c>Users</c> and the one after the status in <c>UserUpdate</c> number it (client build 140;
/// both exist only for a client with <c>avatar_collectibles</c>).
/// </summary>
public enum RoomGuildStandingType
{
    /// <summary>Not a member, or the room is no group's homeroom.</summary>
    None = 0,

    Owner = 1,
    Admin = 2,
    Member = 3,
}

public static class RoomGuildStandings
{
    /// <summary>The standing of a member of the given rank; a request or a block is none.</summary>
    public static RoomGuildStandingType FromRank(GuildMemberRank? rank) =>
        rank switch
        {
            GuildMemberRank.Owner => RoomGuildStandingType.Owner,
            GuildMemberRank.Admin => RoomGuildStandingType.Admin,
            GuildMemberRank.Member => RoomGuildStandingType.Member,
            _ => RoomGuildStandingType.None,
        };
}
