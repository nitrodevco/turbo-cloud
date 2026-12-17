using Turbo.Primitives.Rooms.Object.Logic.Furniture;
using Turbo.Primitives.Rooms.Snapshots.Furniture;

namespace Turbo.Primitives.Rooms.Object.Furniture.Floor;

public interface IRoomFloorItem : IRoomItem
{
    new IFurnitureFloorLogic Logic { get; }
    new RoomFloorItemSnapshot GetSnapshot();
}
