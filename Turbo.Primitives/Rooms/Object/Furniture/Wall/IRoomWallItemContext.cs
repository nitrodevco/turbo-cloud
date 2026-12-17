namespace Turbo.Primitives.Rooms.Object.Furniture.Wall;

public interface IRoomWallItemContext : IRoomItemContext
{
    new IRoomWallItem RoomObject { get; }
}
