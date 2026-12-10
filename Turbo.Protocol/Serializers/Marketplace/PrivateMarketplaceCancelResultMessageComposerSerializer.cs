using Turbo.Primitives.Messages.Outgoing.Marketplace;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Marketplace.Data;

namespace Turbo.Protocol.Serializers.Marketplace;

internal class PrivateMarketplaceCancelResultMessageComposerSerializer(int header)
    : AbstractSerializer<PrivateMarketplaceCancelResultMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        PrivateMarketplaceCancelResultMessageComposer message
    ) => MarketplaceOfferIdsSerializer.Serialize(packet, message.OfferIds, message.Success);
}
