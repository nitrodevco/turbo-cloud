using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Messages.Incoming.Catalog;
using Turbo.Primitives.Messages.Outgoing.Catalog;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Catalog;

public class GetCatalogIndexMessageHandler(
    ICatalogService catalogService,
    IGrainFactory grainFactory
) : IMessageHandler<GetCatalogIndexMessage>
{
    private readonly ICatalogService _catalogService = catalogService;
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        GetCatalogIndexMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        // A page the player may not have is left out of the index, not sent hidden.
        var snapshot = await _catalogService
            .GetCatalogSnapshotForPlayerAsync(message.CatalogType, ctx.PlayerId, ct)
            .ConfigureAwait(false);

        // An index is the root page and everything under it, so a hotel that keeps no pages of
        // this type has nothing to answer with. The client leaves that catalog uninitialised,
        // which is what an empty tree should look like.
        if (!snapshot.PagesById.ContainsKey(snapshot.RootPageId))
            return;

        // The client opens the catalogue on its new additions page when there are any.
        var additions = CatalogNewAdditions.OffersOf(snapshot);
        var hasNewAdditions =
            !additions.IsEmpty
            && await _grainFactory
                .GetPlayerCatalogAdditionsGrain(ctx.PlayerId)
                .HasUnseenAsync(additions, ct)
                .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new CatalogIndexMessageComposer
                {
                    Catalog = snapshot,
                    NewAdditionsAvailable = hasNewAdditions,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
