using Orleans;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Users;

/// <summary>
/// What came of answering an invitation, cancelling one or rejecting them all. The client locks the
/// invitation until it hears this.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record GroupInvitationActionResultMessageComposer : IComposer
{
    /// <summary>The invitation asked about; 0 for all of them.</summary>
    [Id(0)]
    public required int InvitationId { get; init; }

    /// <summary>0 when the invitation is unknown.</summary>
    [Id(1)]
    public required GuildId GuildId { get; init; }

    [Id(2)]
    public required GuildInvitationActionType Action { get; init; }

    [Id(3)]
    public required GuildInvitationResultType Result { get; init; }

    /// <summary>Whether the invitation is still open.</summary>
    [Id(4)]
    public required bool StillPending { get; init; }

    /// <summary>How many invitations the player has left; null in a cancel, which is about somebody else's.</summary>
    [Id(5)]
    public int? PendingCount { get; init; }

    /// <summary>The group after joining it, to redraw its row.</summary>
    [Id(6)]
    public GuildOverviewSnapshot? Guild { get; init; }
}
