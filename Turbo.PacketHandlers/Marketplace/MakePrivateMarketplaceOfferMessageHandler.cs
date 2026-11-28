using System.Threading;
using System.Threading.Tasks;
using Turbo.Messages.Registry;
using Turbo.Primitives.Catalog.Marketplace;
using Turbo.Primitives.Messages.Incoming.Marketplace;
using Turbo.Primitives.Messages.Outgoing.Marketplace;

namespace Turbo.PacketHandlers.Marketplace;

/// <summary>A private offer to one friend (client build 116), answered as a public posting is.</summary>
public class MakePrivateMarketplaceOfferMessageHandler(IMarketplaceService marketplace)
    : IMessageHandler<MakePrivateMarketplaceOfferMessage>
{
    public async ValueTask HandleAsync(
        MakePrivateMarketplaceOfferMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var result = await marketplace
            .MakePrivateOfferAsync(
                ctx.PlayerId,
                message.Price,
                message.ItemRefs,
                message.RecipientId,
                ct
            )
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new PrivateMarketplaceMakeOfferResultMessageComposer { Result = result },
                ct
            )
            .ConfigureAwait(false);
    }
}
