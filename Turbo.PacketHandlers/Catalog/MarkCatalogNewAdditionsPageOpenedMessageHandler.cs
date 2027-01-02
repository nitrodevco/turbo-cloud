using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Messages.Incoming.Catalog;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Catalog;

public class MarkCatalogNewAdditionsPageOpenedMessageHandler(
    ICatalogService catalogService,
    IGrainFactory grainFactory
) : IMessageHandler<MarkCatalogNewAdditionsPageOpenedMessage>
{
    private readonly ICatalogService _catalogService = catalogService;
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        MarkCatalogNewAdditionsPageOpenedMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        if (ctx.PlayerId <= 0)
            return;

        var snapshot = await _catalogService
            .GetCatalogSnapshotForPlayerAsync(CatalogType.Normal, ctx.PlayerId, ct)
            .ConfigureAwait(false);

        await _grainFactory
            .GetPlayerCatalogAdditionsGrain(ctx.PlayerId)
            .MarkSeenAsync(CatalogNewAdditions.OffersOf(snapshot), ct)
            .ConfigureAwait(false);
    }
}
