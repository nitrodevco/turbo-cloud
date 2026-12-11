using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Recycler;
using Turbo.Primitives.Messages.Outgoing.Recycler;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Recycler;

/// <summary>The recycler's prizes page (the client's <c>RecyclerLogic.getPrizeTable</c>).</summary>
public class GetRecyclerPrizesMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<GetRecyclerPrizesMessage>
{
    public async ValueTask HandleAsync(
        GetRecyclerPrizesMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var levels = await grainFactory
            .GetPlayerRecyclerGrain(ctx.PlayerId)
            .GetPrizesAsync(ct)
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(new RecyclerPrizesMessageComposer { Levels = levels }, ct)
            .ConfigureAwait(false);
    }
}
