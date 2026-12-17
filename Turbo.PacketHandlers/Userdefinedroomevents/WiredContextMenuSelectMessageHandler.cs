using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Userdefinedroomevents;

/// <summary>A "Context Menu Item" pressed in a user's or a furni's menu.</summary>
public class WiredContextMenuSelectMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<WiredContextMenuSelectMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        WiredContextMenuSelectMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        if (ctx.RoomId <= 0)
            return;

        await _grainFactory
            .GetRoomGrain(ctx.RoomId)
            .SelectWiredContextMenuAsync(
                ctx.AsActionContext(),
                message.IsUser,
                message.ObjectId,
                message.OptionId,
                ct
            )
            .ConfigureAwait(false);
    }
}
