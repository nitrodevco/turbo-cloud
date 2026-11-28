using Turbo.Primitives.Messages.Outgoing.Marketplace;
using Turbo.Primitives.Packets;

namespace Turbo.Revisions.Revision20260909.Serializers.Marketplace;

internal class PrivateMarketplaceMakeOfferResultMessageComposerSerializer(int header)
    : AbstractSerializer<PrivateMarketplaceMakeOfferResultMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        PrivateMarketplaceMakeOfferResultMessageComposer message
    )
    {
        packet.WriteInteger((int)message.Result);
    }
}
