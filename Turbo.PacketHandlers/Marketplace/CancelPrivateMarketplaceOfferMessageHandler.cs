using System.Threading;
using System.Threading.Tasks;
using Turbo.Messages.Registry;
using Turbo.Primitives.Catalog.Marketplace;
using Turbo.Primitives.Messages.Incoming.Marketplace;
using Turbo.Primitives.Messages.Outgoing.Marketplace;

namespace Turbo.PacketHandlers.Marketplace;

/// <summary>
/// Taking back a private offer (client build 116): an own offer is taken back as a public one is,
/// and the answer names the one asked for, so the client releases its button.
/// </summary>
public class CancelPrivateMarketplaceOfferMessageHandler(IMarketplaceService marketplace)
    : IMessageHandler<CancelPrivateMarketplaceOfferMessage>
{
    public async ValueTask HandleAsync(
        CancelPrivateMarketplaceOfferMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var success = await marketplace
            .CancelOfferAsync(ctx.PlayerId, message.OfferId, ct)
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new PrivateMarketplaceCancelResultMessageComposer
                {
                    OfferIds = [message.OfferId],
                    Success = success,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
