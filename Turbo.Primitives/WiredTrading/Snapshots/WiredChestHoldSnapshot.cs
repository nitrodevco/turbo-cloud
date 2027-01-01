using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Inventory.Snapshots;

namespace Turbo.Primitives.WiredTrading.Snapshots;

/// <summary>What one chest set aside for a player's open contract trade.</summary>
[GenerateSerializer, Immutable]
public sealed record WiredChestHoldSnapshot
{
    [Id(0)]
    public required ImmutableArray<FurnitureItemSnapshot> Items { get; init; }

    [Id(1)]
    public required int Coins { get; init; }

    /// <summary>What the chest had not enough of; no nodes when it covered everything.</summary>
    [Id(2)]
    public required TradeRequirementRuleSnapshot Missing { get; init; }
}
