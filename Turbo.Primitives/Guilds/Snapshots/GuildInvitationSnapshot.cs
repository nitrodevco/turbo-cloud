using System;
using Orleans;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Guilds.Snapshots;

/// <summary>One open invitation: the group, who it came from and when.</summary>
[GenerateSerializer, Immutable]
public sealed record GuildInvitationSnapshot
{
    [Id(0)]
    public required int InvitationId { get; init; }

    [Id(1)]
    public required GuildId GuildId { get; init; }

    /// <summary>The player it is for.</summary>
    [Id(2)]
    public required PlayerId PlayerId { get; init; }

    /// <summary>Who invited them; 0 for the homeroom's wired.</summary>
    [Id(3)]
    public required PlayerId InviterId { get; init; }

    [Id(4)]
    public required DateTime CreatedAt { get; init; }
}
