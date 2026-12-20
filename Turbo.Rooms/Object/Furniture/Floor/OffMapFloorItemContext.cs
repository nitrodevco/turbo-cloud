using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Snapshots.Mapping;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Object.Furniture.Floor;

/// <summary>
/// The context of a floor item that stands on an off-map stack (<see cref="RoomOffMapItems"/>):
/// its tile is the stack's id, it changes no tile of the map, and the room is told nothing of
/// it, since no client was ever sent the item.
/// </summary>
public sealed class OffMapFloorItemContext(
    RoomGrain roomGrain,
    IRoomFloorItem roomObject,
    int stackId
) : RoomItemContext<IRoomFloorItem>(roomGrain, roomObject), IRoomFloorItemContext
{
    // The stack it stands on now; the one it was made for until it stands there.
    public int GetTileIdx() => _roomGrain.FurniModule.OffMapStackOf(RoomObject.ObjectId) ?? stackId;

    public int GetTileIdx(int x, int y) => _roomGrain.ToIdx(x, y);

    public void RefreshTile() { }

    public Task<RoomTileSnapshot> GetTileSnapshotAsync(CancellationToken ct) =>
        _roomGrain.GetTileSnapshotAsync(RoomObject.X, RoomObject.Y, ct);

    public override Task UpdateItemAsync() => Task.CompletedTask;

    public override Task RefreshStuffDataAsync() => Task.CompletedTask;
}
