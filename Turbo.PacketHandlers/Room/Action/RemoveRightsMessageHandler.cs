using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Room.Action;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Room.Action;

public class RemoveRightsMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<RemoveRightsMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        RemoveRightsMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        if (ctx is null || ctx.RoomId <= 0 || message.PlayerIds.Count < 1)
            return;

        await _grainFactory
            .GetRoomGrain(ctx.RoomId)
            .RemoveRightsFromPlayersAsync(ctx.AsActionContext(), [.. message.PlayerIds], ct)
            .ConfigureAwait(false);
    }
}
