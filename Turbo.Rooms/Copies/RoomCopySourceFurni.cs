using Turbo.Database.Entities.Furniture;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Snapshots;

namespace Turbo.Rooms.Copies;

/// <summary>A furni of the room being exported, as its row keeps it.</summary>
internal sealed record RoomCopySourceFurni(
    int Id,
    IPlacedFurnitureEntity Row,
    FurnitureDefinitionSnapshot Definition,
    string Logic,
    IExtraData ExtraData
)
{
    public bool IsWall => Definition.ProductType == ProductType.Wall;

    /// <summary>What the wired of a copy names it by: its id, a wall furni's negative.</summary>
    public long CopyId => IsWall ? -Id : Id;
}
