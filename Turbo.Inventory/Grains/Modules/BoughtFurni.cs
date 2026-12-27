using System.Collections.Generic;
using Turbo.Furniture.Custody;
using Turbo.Primitives.Furniture.Snapshots;

namespace Turbo.Inventory.Grains.Modules;

/// <summary>The rows of a bought offer's furni and the definition of each, in the same order.</summary>
internal sealed record BoughtFurni(
    IReadOnlyList<CustodyFurni> Rows,
    IReadOnlyList<FurnitureDefinitionSnapshot> Definitions
)
{
    public static BoughtFurni None { get; } = new([], []);
}
