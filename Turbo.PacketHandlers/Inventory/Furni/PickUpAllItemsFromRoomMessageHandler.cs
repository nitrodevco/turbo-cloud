using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Inventory.Furni;
using Turbo.Primitives.Messages.Outgoing.Inventory.Furni;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Inventory.Furni;

/// <summary>
/// "Pick up furni from here" on the inventory's By Room tab (client build 116). The rows say first
/// whether any of the player's furni stand there, so a room id the client makes up loads no room;
/// then the room sends them home, wherever the player is. The client waits for the answer, so it
/// is answered either way: true once nothing of theirs is left there.
/// </summary>
/// <remarks>
/// The handler asks the inventory and then the room, and neither awaits the other: the room
/// awaits the inventory when it hands the furni over.
/// </remarks>
public class PickUpAllItemsFromRoomMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<PickUpAllItemsFromRoomMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        PickUpAllItemsFromRoomMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var standing =
            message.RoomId.Value > 0
            && await _grainFactory
                .GetInventoryGrain(ctx.PlayerId)
                .GetFurnitureCountInRoomAsync(message.RoomId, ct)
                .ConfigureAwait(false) > 0;

        var success =
            !standing
            || await _grainFactory
                .GetRoomGrain(message.RoomId)
                .PickUpAllOwnedFromAfarAsync(ctx.PlayerId, ct)
                .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new PickUpAllItemsFromRoomResultEventMessageComposer
                {
                    RoomId = message.RoomId,
                    Success = success,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
