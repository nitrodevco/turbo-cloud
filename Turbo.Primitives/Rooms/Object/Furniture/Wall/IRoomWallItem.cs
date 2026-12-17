using Turbo.Primitives.Rooms.Object.Logic.Furniture;
using Turbo.Primitives.Rooms.Snapshots.Furniture;

namespace Turbo.Primitives.Rooms.Object.Furniture.Wall;

public interface IRoomWallItem : IRoomItem
{
    new IFurnitureWallLogic Logic { get; }
    public int WallOffset { get; }

    public void SetWallOffset(int wallOffset);
    new RoomWallItemSnapshot GetSnapshot();
    public string ConvertWallPositionToString();
}
