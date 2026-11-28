using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Room.Avatar;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Room.Avatar;

/// <summary>
/// Turns the avatar whole towards a tile: build 116's drag to turn, let go of.
/// </summary>
public class TurnToMessageHandler(IGrainFactory grainFactory) : IMessageHandler<TurnToMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        TurnToMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        if (ctx.RoomId <= 0)
            return;

        await _grainFactory
            .GetRoomGrain(ctx.RoomId)
            .TurnToAsync(ctx.AsActionContext(), message.X, message.Y, ct)
            .ConfigureAwait(false);
    }
}
