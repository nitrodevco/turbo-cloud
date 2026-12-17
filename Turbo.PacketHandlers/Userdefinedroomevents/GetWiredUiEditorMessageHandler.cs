using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Userdefinedroomevents;

/// <summary>The contents of a wired UI furni, for its window editor.</summary>
public class GetWiredUiEditorMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<GetWiredUiEditorMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        GetWiredUiEditorMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        if (ctx.RoomId <= 0)
            return;

        var ui = await _grainFactory
            .GetRoomGrain(ctx.RoomId)
            .GetWiredUiAsync(ctx.AsActionContext(), message.FurniId, ct)
            .ConfigureAwait(false);

        if (ui is not null)
            await ctx.SendComposerAsync(new WiredUiEditorMessageComposer { Ui = ui }, ct)
                .ConfigureAwait(false);
    }
}
