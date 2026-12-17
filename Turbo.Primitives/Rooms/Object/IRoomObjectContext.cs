using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Grains;

namespace Turbo.Primitives.Rooms.Object;

public interface IRoomObjectContext
{
    public RoomId RoomId { get; }
    public IRoomGrain Room { get; }

    public RoomObjectId ObjectId { get; }
    public IRoomObject RoomObject { get; }

    public Task PublishRoomEventAsync(RoomEvent evt, CancellationToken ct);
    public Task SendComposerToRoomAsync(IComposer composer);
}
