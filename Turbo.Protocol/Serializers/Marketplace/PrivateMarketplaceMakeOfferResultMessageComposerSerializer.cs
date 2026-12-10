using Turbo.Primitives.Messages.Outgoing.Marketplace;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Marketplace;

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
