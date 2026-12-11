using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Recycler;
using Turbo.Primitives.Messages.Outgoing.Recycler;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Recycler;

/// <summary>
/// The recycle button (the client's <c>RecyclerLogic.executeRecycler</c>). The client waits for
/// the answer and for a new status: a recycle that starts a cool down is followed by it.
/// </summary>
public class RecycleItemsMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<RecycleItemsMessage>
{
    public async ValueTask HandleAsync(
        RecycleItemsMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var recycler = grainFactory.GetPlayerRecyclerGrain(ctx.PlayerId);
        var result = await recycler.RecycleAsync(message.ItemIds, ct).ConfigureAwait(false);

        await ctx.SendComposerAsync(new RecyclerFinishedMessageComposer { Result = result }, ct)
            .ConfigureAwait(false);

        var status = await recycler.GetStatusAsync(ct).ConfigureAwait(false);

        await ctx.SendComposerAsync(new RecyclerStatusMessageComposer { Status = status }, ct)
            .ConfigureAwait(false);
    }
}
