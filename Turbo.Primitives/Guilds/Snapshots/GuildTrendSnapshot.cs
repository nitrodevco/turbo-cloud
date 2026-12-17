using Orleans;

namespace Turbo.Primitives.Guilds.Snapshots;

/// <summary>A group that has been growing, and by how many members.</summary>
[GenerateSerializer, Immutable]
public sealed record GuildTrendSnapshot
{
    [Id(0)]
    public required GuildId GuildId { get; init; }

    [Id(1)]
    public required string Name { get; init; }

    /// <summary>Members who joined lately and are still in it.</summary>
    [Id(2)]
    public required int RecentJoins { get; init; }
}
