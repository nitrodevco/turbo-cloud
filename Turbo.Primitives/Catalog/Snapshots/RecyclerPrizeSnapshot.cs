using Orleans;
using Turbo.Primitives.Furniture.Enums;

namespace Turbo.Primitives.Catalog.Snapshots;

/// <summary>One furni the recycler can give: the definition's name, kind and sprite.</summary>
[GenerateSerializer, Immutable]
public sealed record RecyclerPrizeSnapshot
{
    [Id(0)]
    public required string ProductCode { get; init; }

    [Id(1)]
    public required ProductType ProductType { get; init; }

    [Id(2)]
    public required int SpriteId { get; init; }

    [Id(3)]
    public required int DefinitionId { get; init; }
}
