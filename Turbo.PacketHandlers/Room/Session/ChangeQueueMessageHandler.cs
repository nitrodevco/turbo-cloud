using System.Threading;
using System.Threading.Tasks;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Room.Session;
using Turbo.Primitives.Rooms;

namespace Turbo.PacketHandlers.Room.Session;

/// <summary>
/// The queue window's change button, for the line of the full room the player waits in: to
/// watch the room as a spectator while waiting, or back (<c>docs/room-queue.md</c>).
/// </summary>
public class ChangeQueueMessageHandler(IRoomService roomService)
    : IMessageHandler<ChangeQueueMessage>
{
    private readonly IRoomService _roomService = roomService;

    public async ValueTask HandleAsync(
        ChangeQueueMessage message,
        MessageContext ctx,
        CancellationToken ct
    ) =>
        await _roomService.ChangeQueueAsync(ctx.PlayerId, message.Target, ct).ConfigureAwait(false);
}
