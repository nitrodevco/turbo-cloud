using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Object.Furniture;

public abstract class RoomItemContext<TObject>(RoomGrain roomGrain, TObject roomObject)
    : RoomObjectContext<TObject>(roomGrain, roomObject),
        IRoomItemContext
    where TObject : IRoomItem
{
    public FurnitureDefinitionSnapshot Definition => _roomObject.Definition;

    IRoomItem IRoomItemContext.RoomObject => RoomObject;

    public virtual Task UpdateItemAsync() =>
        SendComposerToRoomAsync(RoomObject.GetUpdateComposer());

    public virtual Task RefreshStuffDataAsync() =>
        SendComposerToRoomAsync(RoomObject.GetRefreshStuffDataComposer());
}
