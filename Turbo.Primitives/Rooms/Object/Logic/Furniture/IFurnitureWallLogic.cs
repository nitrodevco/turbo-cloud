using Turbo.Primitives.Rooms.Object.Furniture.Wall;

namespace Turbo.Primitives.Rooms.Object.Logic.Furniture;

public interface IFurnitureWallLogic : IFurnitureLogic
{
    new IRoomWallItemContext Context { get; }
}
