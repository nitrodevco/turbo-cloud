using System.Threading;
using System.Threading.Tasks;
using Turbo.Messages.Registry;
using Turbo.Primitives.Catalog.Marketplace;
using Turbo.Primitives.Messages.Incoming.Marketplace;
using Turbo.Primitives.Messages.Outgoing.Marketplace;

namespace Turbo.PacketHandlers.Marketplace;

/// <summary>
/// "Recall all" on "My private offers" (client build 128): every open private offer the player
/// made is taken back, and the answer names each one, which the client releases with its "all"
/// lock before it asks for the list again. It succeeds as the public recall all does, also with
/// nothing to take back; an offer bought in between shows as sold in that list.
/// </summary>
public class CancelAllPrivateMarketplaceOffersMessageHandler(IMarketplaceService marketplace)
    : IMessageHandler<CancelAllPrivateMarketplaceOffersMessage>
{
    public async ValueTask HandleAsync(
        CancelAllPrivateMarketplaceOffersMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var offerIds = await marketplace
            .CancelAllPrivateOffersAsync(ctx.PlayerId, ct)
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new PrivateMarketplaceCancelResultMessageComposer
                {
                    OfferIds = offerIds,
                    Success = true,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
