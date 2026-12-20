using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Snapshots;

namespace Turbo.Primitives.Furniture.Providers;

public static class FurnitureDefinitionProviderExtensions
{
    /// <summary>
    /// The definition a furni type names when the client, or something stored as the client
    /// sends it, says which kind it is: the definition with that id, when it is of that kind.
    /// Null for an id no definition has, and for a floor furni named as a wall item or the
    /// other way round.
    /// </summary>
    public static FurnitureDefinitionSnapshot? TryGetDefinition(
        this IFurnitureDefinitionProvider definitions,
        ProductType productType,
        int typeId
    ) =>
        definitions.TryGetDefinition(typeId) is { } definition
        && definition.ProductType == productType
            ? definition
            : null;
}
