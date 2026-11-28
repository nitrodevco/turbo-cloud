using System.Threading;
using System.Threading.Tasks;
using Turbo.Messages.Registry;
using Turbo.Primitives.Catalog.Marketplace;
using Turbo.Primitives.Messages.Incoming.Marketplace;
using Turbo.Primitives.Messages.Outgoing.Marketplace;

namespace Turbo.PacketHandlers.Marketplace;

/// <summary>Buying a private offer made to the player (client build 116); the answer names the offer asked for.</summary>
public class BuyPrivateMarketplaceOfferMessageHandler(IMarketplaceService marketplace)
    : IMessageHandler<BuyPrivateMarketplaceOfferMessage>
{
    public async ValueTask HandleAsync(
        BuyPrivateMarketplaceOfferMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var result = await marketplace
            .BuyPrivateOfferAsync(ctx.PlayerId, message.OfferId, ct)
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new PrivateMarketplaceBuyResultMessageComposer
                {
                    Result = result,
                    OfferId = message.OfferId,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
