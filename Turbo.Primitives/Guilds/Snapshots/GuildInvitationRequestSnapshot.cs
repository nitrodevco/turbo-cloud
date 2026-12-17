using Orleans;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;

namespace Turbo.Primitives.Guilds.Snapshots;

/// <summary>
/// An invitation a group has allowed and now asks the invited player's side to take: the group's
/// own rules are checked by then, the player's are not.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record GuildInvitationRequestSnapshot
{
    /// <summary>The group as the invited player's popup draws it.</summary>
    [Id(0)]
    public required GuildOverviewSnapshot Guild { get; init; }

    /// <summary>Who invites; 0 for wired.</summary>
    [Id(1)]
    public required PlayerId InviterId { get; init; }

    /// <summary>The room it comes from, or 0 from the invite friends window.</summary>
    [Id(2)]
    public required RoomId RoomId { get; init; }

    [Id(3)]
    public required GuildInvitationSourceType Source { get; init; }
}
