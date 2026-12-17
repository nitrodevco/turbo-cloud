using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Rooms.Snapshots.Mapping;

namespace Turbo.Primitives.Rooms.Object.Furniture.Floor;

public interface IRoomFloorItemContext : IRoomItemContext
{
    new IRoomFloorItem RoomObject { get; }
    public int GetTileIdx();
    public int GetTileIdx(int x, int y);
    public void RefreshTile();
    public Task<RoomTileSnapshot> GetTileSnapshotAsync(CancellationToken ct);
}
