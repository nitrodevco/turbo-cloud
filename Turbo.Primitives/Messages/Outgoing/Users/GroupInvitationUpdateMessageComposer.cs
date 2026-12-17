using Orleans;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;

namespace Turbo.Primitives.Messages.Outgoing.Users;

/// <summary>
/// The player was invited to a group, or an invitation of theirs is gone. The group, the room and the
/// inviter are only sent for a new one.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record GroupInvitationUpdateMessageComposer : IComposer
{
    [Id(0)]
    public required GuildInvitationChangeType ChangeType { get; init; }

    [Id(1)]
    public required int InvitationId { get; init; }

    [Id(2)]
    public required GuildId GuildId { get; init; }

    [Id(3)]
    public required int PendingCount { get; init; }

    /// <summary>
    /// The room it was sent from, which the popup's "do not show again in this room" is about. For 0,
    /// an invitation from elsewhere, the client shows no popup but a notification.
    /// </summary>
    [Id(4)]
    public RoomId RoomId { get; init; }

    /// <summary>Set for a new invitation.</summary>
    [Id(5)]
    public GuildOverviewSnapshot? Guild { get; init; }

    /// <summary>0 for wired.</summary>
    [Id(6)]
    public PlayerId InviterId { get; init; }

    [Id(7)]
    public string InviterName { get; init; } = string.Empty;
}
