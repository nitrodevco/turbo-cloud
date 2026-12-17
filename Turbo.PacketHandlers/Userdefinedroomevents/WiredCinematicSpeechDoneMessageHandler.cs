using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Userdefinedroomevents;

/// <summary>A cinematic speech card ended on the user's screen; one of a room they left counts for nothing.</summary>
public class WiredCinematicSpeechDoneMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<WiredCinematicSpeechDoneMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        WiredCinematicSpeechDoneMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        if (ctx.RoomId <= 0 || message.RoomId != ctx.RoomId)
            return;

        await _grainFactory
            .GetRoomGrain(ctx.RoomId)
            .WiredCinematicSpeechDoneAsync(
                ctx.AsActionContext(),
                message.SpeechId,
                message.Reason,
                ct
            )
            .ConfigureAwait(false);
    }
}
