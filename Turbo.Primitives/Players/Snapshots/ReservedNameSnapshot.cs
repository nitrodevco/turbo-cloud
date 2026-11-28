using Orleans;

namespace Turbo.Primitives.Players.Snapshots;

/// <summary>An old name a player keeps reserved after a paid name change; the id is its row's.</summary>
[GenerateSerializer, Immutable]
public sealed record ReservedNameSnapshot
{
    [Id(0)]
    public required int Id { get; init; }

    [Id(1)]
    public required string Name { get; init; }
}
