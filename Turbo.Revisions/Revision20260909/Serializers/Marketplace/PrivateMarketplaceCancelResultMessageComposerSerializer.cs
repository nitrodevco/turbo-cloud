using Turbo.Primitives.Messages.Outgoing.Marketplace;
using Turbo.Primitives.Packets;
using Turbo.Revisions.Revision20260909.Serializers.Marketplace.Data;

namespace Turbo.Revisions.Revision20260909.Serializers.Marketplace;

internal class PrivateMarketplaceCancelResultMessageComposerSerializer(int header)
    : AbstractSerializer<PrivateMarketplaceCancelResultMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        PrivateMarketplaceCancelResultMessageComposer message
    ) => MarketplaceOfferIdsSerializer.Serialize(packet, message.OfferIds, message.Success);
}
