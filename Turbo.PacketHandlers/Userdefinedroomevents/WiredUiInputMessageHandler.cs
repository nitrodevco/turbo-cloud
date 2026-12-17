using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Userdefinedroomevents;

/// <summary>A press in a wired window, or the window closed.</summary>
public class WiredUiInputMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<WiredUiInputMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        WiredUiInputMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        if (ctx.RoomId <= 0)
            return;

        await _grainFactory
            .GetRoomGrain(ctx.RoomId)
            .WiredUiInputAsync(
                ctx.AsActionContext(),
                message.FurniId,
                message.RequestId,
                message.Input,
                message.Value,
                ct
            )
            .ConfigureAwait(false);
    }
}
