using Orleans;
using Turbo.Primitives.Guilds.Enums;

namespace Turbo.Primitives.Guilds.Snapshots;

/// <summary>What came of accepting or cancelling an invitation.</summary>
[GenerateSerializer, Immutable]
public sealed record GuildInvitationActionResultSnapshot
{
    [Id(0)]
    public required GuildInvitationResultType Result { get; init; }

    /// <summary>Whether the invitation is still open, so the client keeps its row.</summary>
    [Id(1)]
    public required bool StillPending { get; init; }

    /// <summary>The group as its new member sees it, after accepting.</summary>
    [Id(2)]
    public GuildOverviewSnapshot? Guild { get; init; }

    /// <summary>Refused, with the invitation left open to try again later.</summary>
    public static GuildInvitationActionResultSnapshot Kept(GuildInvitationResultType result) =>
        new() { Result = result, StillPending = true };

    /// <summary>Refused, and there is no invitation any more.</summary>
    public static GuildInvitationActionResultSnapshot Gone(GuildInvitationResultType result) =>
        new() { Result = result, StillPending = false };
}
