using Orleans;
using Turbo.Primitives.Catalog.Enums;

namespace Turbo.Primitives.Catalog.Snapshots;

/// <summary>How a recycle ended, and the inventory id of the prize it gave (0 when it gave none).</summary>
[GenerateSerializer, Immutable]
public sealed record RecyclerResultSnapshot
{
    [Id(0)]
    public required RecyclerFinishedType Status { get; init; }

    [Id(1)]
    public required int PrizeId { get; init; }

    public static RecyclerResultSnapshot Failed { get; } =
        new() { Status = RecyclerFinishedType.Failed, PrizeId = 0 };
}
