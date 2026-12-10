using Turbo.Primitives.Messages.Outgoing.Marketplace;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Marketplace;

internal class PrivateMarketplaceBuyResultMessageComposerSerializer(int header)
    : AbstractSerializer<PrivateMarketplaceBuyResultMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        PrivateMarketplaceBuyResultMessageComposer message
    )
    {
        packet.WriteInteger((int)message.Result).WriteInteger(message.OfferId);
    }
}
