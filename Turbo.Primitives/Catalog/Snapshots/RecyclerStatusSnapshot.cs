using Orleans;
using Turbo.Primitives.Catalog.Enums;

namespace Turbo.Primitives.Catalog.Snapshots;

/// <summary>Whether a player may recycle now, and the seconds until they may when cooling down.</summary>
[GenerateSerializer, Immutable]
public sealed record RecyclerStatusSnapshot
{
    [Id(0)]
    public required RecyclerStatusType Status { get; init; }

    [Id(1)]
    public required int TimeoutSeconds { get; init; }
}
