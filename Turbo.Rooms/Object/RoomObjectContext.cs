using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Object;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Object;

public abstract class RoomObjectContext<TObject>(RoomGrain roomGrain, TObject roomObject)
    : RoomGrainComponent(roomGrain),
        IRoomObjectContext
    where TObject : IRoomObject
{
    protected readonly TObject _roomObject = roomObject;

    public RoomId RoomId => State.RoomId;
    public IRoomGrain Room => _roomGrain;

    public RoomObjectId ObjectId => _roomObject.ObjectId;
    public TObject RoomObject => _roomObject;

    IRoomObject IRoomObjectContext.RoomObject => RoomObject;

    public Task PublishRoomEventAsync(RoomEvent evt, CancellationToken ct) =>
        _roomGrain.PublishRoomEventAsync(evt, ct);

    // Object logic runs inside a room tick and carries no token of its own.
    public Task SendComposerToRoomAsync(IComposer composer) =>
        _roomGrain.SendComposerToRoomAsync(composer, CancellationToken.None);
}
