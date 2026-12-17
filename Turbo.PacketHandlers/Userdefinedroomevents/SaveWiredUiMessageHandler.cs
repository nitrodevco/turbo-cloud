using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Userdefinedroomevents;

/// <summary>A wired window saved; the editor waits for the answer.</summary>
public class SaveWiredUiMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<SaveWiredUiMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        SaveWiredUiMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        if (ctx.RoomId <= 0)
            return;

        var error = await _grainFactory
            .GetRoomGrain(ctx.RoomId)
            .SaveWiredUiAsync(ctx.AsActionContext(), message.Ui, ct)
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new WiredUiSaveResultMessageComposer
                {
                    FurniId = message.Ui.FurniId,
                    Error = error,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
