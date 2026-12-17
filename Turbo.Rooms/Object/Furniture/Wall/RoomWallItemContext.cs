using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Object.Furniture.Wall;

public sealed class RoomWallItemContext(RoomGrain roomGrain, IRoomWallItem roomObject)
    : RoomItemContext<IRoomWallItem>(roomGrain, roomObject),
        IRoomWallItemContext { }
