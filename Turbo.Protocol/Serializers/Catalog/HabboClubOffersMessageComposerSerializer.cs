using Turbo.Primitives.Messages.Outgoing.Catalog;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Catalog.Data;

namespace Turbo.Protocol.Serializers.Catalog;

internal class HabboClubOffersMessageComposerSerializer(int header)
    : AbstractSerializer<HabboClubOffersMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, HabboClubOffersMessageComposer message)
    {
        packet.WriteInteger(message.Offers.Length);

        foreach (var offer in message.Offers)
            ClubOfferSerializer.Serialize(packet, offer);

        packet.WriteInteger((int)message.RequestSource);
    }
}
