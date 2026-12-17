using Orleans;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Rooms;

namespace Turbo.Primitives.Guilds.Snapshots;

/// <summary>A group as the groups window and an invitation draw it, for one viewer.</summary>
[GenerateSerializer, Immutable]
public sealed record GuildOverviewSnapshot
{
    [Id(0)]
    public required GuildId GuildId { get; init; }

    [Id(1)]
    public required string Name { get; init; }

    [Id(2)]
    public required string Description { get; init; }

    [Id(3)]
    public required string BadgeCode { get; init; }

    [Id(4)]
    public required int MemberCount { get; init; }

    /// <summary>What the viewer is to the group.</summary>
    [Id(5)]
    public required GuildOverviewRoleType Role { get; init; }

    [Id(6)]
    public required RoomId RoomId { get; init; }
}
