using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Userdefinedroomevents;

/// <summary>"Skip" pressed while wired controls the camera.</summary>
public class SkipWiredCinematicMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<SkipWiredCinematicMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        SkipWiredCinematicMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        if (ctx.RoomId <= 0)
            return;

        await _grainFactory
            .GetRoomGrain(ctx.RoomId)
            .SkipWiredCinematicAsync(ctx.AsActionContext(), ct)
            .ConfigureAwait(false);
    }
}
