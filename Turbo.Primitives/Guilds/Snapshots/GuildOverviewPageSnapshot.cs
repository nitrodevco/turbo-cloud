using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Guilds.Snapshots;

/// <summary>One page of a list of the groups window.</summary>
[GenerateSerializer, Immutable]
public sealed record GuildOverviewPageSnapshot
{
    /// <summary>Every group the list and the search match, not just this page.</summary>
    [Id(0)]
    public required int TotalEntries { get; init; }

    [Id(1)]
    public required ImmutableArray<GuildOverviewEntrySnapshot> Entries { get; init; }
}
