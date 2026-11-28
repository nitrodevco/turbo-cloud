using System.Threading;
using System.Threading.Tasks;
using Turbo.Messages.Registry;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Marketplace;
using Turbo.Primitives.Messages.Incoming.Marketplace;
using Turbo.Primitives.Messages.Outgoing.Marketplace;
using Turbo.Primitives.Networking;

namespace Turbo.PacketHandlers.Marketplace;

/// <summary>
/// Client build 116's private pages: each list is answered under its own header, which the client
/// matches to the page that asked.
/// </summary>
public class GetPrivateMarketplaceOffersMessageHandler(IMarketplaceService marketplace)
    : IMessageHandler<GetPrivateMarketplaceOffersMessage>
{
    public async ValueTask HandleAsync(
        GetPrivateMarketplaceOffersMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var offers = await marketplace
            .GetPrivateOffersAsync(ctx.PlayerId, message.Direction, ct)
            .ConfigureAwait(false);

        IComposer list =
            message.Direction == MarketplacePrivateOfferDirectionType.Received
                ? new PrivateMarketplaceOffersReceivedMessageComposer { Offers = offers }
                : new PrivateMarketplaceOffersSentMessageComposer { Offers = offers };

        await ctx.SendComposerAsync(list, ct).ConfigureAwait(false);
    }
}
