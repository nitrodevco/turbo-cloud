using Turbo.Primitives.Messages.Outgoing.Collectibles;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Collectibles;

internal class NftStoreOffersMessageComposerSerializer(int header)
    : AbstractSerializer<NftStoreOffersMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, NftStoreOffersMessageComposer message)
    {
        packet.WriteInteger(0);
    }
}
