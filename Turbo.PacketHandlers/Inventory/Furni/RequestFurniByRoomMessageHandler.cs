using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Inventory.Furni;
using Turbo.Primitives.Messages.Outgoing.Inventory.Furni;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Inventory.Furni;

/// <summary>
/// The inventory's By Room tab (client build 116): the rooms where the player's own furni stand,
/// to the session that opened it.
/// </summary>
public class RequestFurniByRoomMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<RequestFurniByRoomMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        RequestFurniByRoomMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var rooms = await _grainFactory
            .GetInventoryGrain(ctx.PlayerId)
            .GetFurnitureRoomsAsync(ct)
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new FurniByRoomInventoryEventMessageComposer { Rooms = rooms },
                ct
            )
            .ConfigureAwait(false);
    }
}
