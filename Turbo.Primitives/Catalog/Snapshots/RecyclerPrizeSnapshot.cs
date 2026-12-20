using Orleans;
using Turbo.Primitives.Furniture.Enums;

namespace Turbo.Primitives.Catalog.Snapshots;

/// <summary>One furni the recycler can give: the definition's name, kind and id.</summary>
[GenerateSerializer, Immutable]
public sealed record RecyclerPrizeSnapshot
{
    [Id(0)]
    public required string ProductCode { get; init; }

    [Id(1)]
    public required ProductType ProductType { get; init; }

    // 2 was the sprite id; the client is sent the definition's id.

    [Id(3)]
    public required int DefinitionId { get; init; }
}
