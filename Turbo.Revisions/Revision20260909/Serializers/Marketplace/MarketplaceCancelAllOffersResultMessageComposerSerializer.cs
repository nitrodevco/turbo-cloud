using Turbo.Primitives.Messages.Outgoing.Marketplace;
using Turbo.Primitives.Packets;
using Turbo.Revisions.Revision20260909.Serializers.Marketplace.Data;

namespace Turbo.Revisions.Revision20260909.Serializers.Marketplace;

/// <summary>Flash parser <c>_-21H</c> (MarketplaceCancelAllOffersResult): the offer ids taken back, then whether it worked.</summary>
internal class MarketplaceCancelAllOffersResultMessageComposerSerializer(int header)
    : AbstractSerializer<MarketplaceCancelAllOffersResultMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        MarketplaceCancelAllOffersResultMessageComposer message
    ) => MarketplaceOfferIdsSerializer.Serialize(packet, message.OfferIds, message.Success);
}
