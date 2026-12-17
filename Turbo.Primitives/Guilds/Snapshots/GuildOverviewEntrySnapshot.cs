using System;
using Orleans;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Guilds.Snapshots;

/// <summary>
/// One row of the groups window. What follows the group depends on the list: the invitation's
/// fields in the invitations, the score in the trending groups, the creation date in the new ones.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record GuildOverviewEntrySnapshot
{
    [Id(0)]
    public required GuildOverviewSnapshot Guild { get; init; }

    [Id(1)]
    public int InvitationId { get; init; }

    /// <summary>Who invited the viewer; 0 for wired.</summary>
    [Id(2)]
    public PlayerId InviterId { get; init; }

    /// <summary>Empty for wired and for an account that is gone.</summary>
    [Id(3)]
    public string InviterName { get; init; } = string.Empty;

    /// <summary>How many joined the group lately.</summary>
    [Id(4)]
    public int Score { get; init; }

    [Id(5)]
    public DateTime CreatedAt { get; init; }
}
