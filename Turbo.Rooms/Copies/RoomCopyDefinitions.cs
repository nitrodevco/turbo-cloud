using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;

namespace Turbo.Rooms.Copies;

/// <summary>How a copy's furni is known here.</summary>
internal static class RoomCopyDefinitions
{
    /// <summary>
    /// By its class name; by its sprite id only when the copy has no name for it. Null for one this
    /// hotel lacks, or has as the other kind of furni.
    /// </summary>
    public static FurnitureDefinitionSnapshot? DefinitionOf(
        this IFurnitureDefinitionProvider definitions,
        string? name,
        ProductType type,
        int sprite
    )
    {
        var definition = string.IsNullOrWhiteSpace(name)
            ? definitions.TryGetDefinitionBySprite(type, sprite)
            : definitions.TryGetDefinitionByName(name);

        return definition?.ProductType == type ? definition : null;
    }
}
