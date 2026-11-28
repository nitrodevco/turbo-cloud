using Turbo.Primitives.Messages.Outgoing.Marketplace;
using Turbo.Primitives.Packets;
using Turbo.Revisions.Revision20260909.Serializers.Marketplace.Data;

namespace Turbo.Revisions.Revision20260909.Serializers.Marketplace;

/// <summary>
/// Either private offer list (client build 116, <c>UnknownClass_d7fa0e</c>): per offer the
/// recipient's and the seller's ids, then the public row's layout without its offer count. Its
/// parser reads only types 1 to 4, which is every type Turbo writes.
/// </summary>
internal abstract class PrivateMarketplaceOffersMessageComposerSerializer<TComposer>(int header)
    : AbstractSerializer<TComposer>(header)
    where TComposer : PrivateMarketplaceOffersMessageComposer
{
    protected override void Serialize(IServerPacket packet, TComposer message)
    {
        packet.WriteInteger(message.Offers.Length);

        foreach (var offer in message.Offers)
        {
            packet.WriteInteger(offer.RecipientId).WriteInteger(offer.SellerId);
            MarketplaceOfferSerializer.SerializeHead(packet, offer.Offer);
        }
    }
}
