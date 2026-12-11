using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Recycler;
using Turbo.Primitives.Messages.Outgoing.Recycler;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Recycler;

/// <summary>The recycler page opening (the client's <c>RecyclerLogic.init</c>).</summary>
public class GetRecyclerStatusMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<GetRecyclerStatusMessage>
{
    public async ValueTask HandleAsync(
        GetRecyclerStatusMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var status = await grainFactory
            .GetPlayerRecyclerGrain(ctx.PlayerId)
            .GetStatusAsync(ct)
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(new RecyclerStatusMessageComposer { Status = status }, ct)
            .ConfigureAwait(false);
    }
}
