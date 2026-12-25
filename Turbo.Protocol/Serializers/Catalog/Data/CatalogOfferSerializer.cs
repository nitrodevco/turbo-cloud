using System.Linq;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Players.Enums;

namespace Turbo.Protocol.Serializers.Catalog.Data;

internal class CatalogOfferSerializer
{
    public static void Serialize(IServerPacket packet, CatalogOfferSnapshot offer)
    {
        packet
            .WriteInteger(offer.Id)
            .WriteString(offer.LocalizationId)
            .WriteBoolean(offer.Rentable)
            .WriteInteger(offer.CostCredits)
            .WriteInteger(offer.CostCurrency)
            .WriteInteger(offer.ActivityPointType ?? 0)
            .WriteInteger(offer.CostSilver)
            .WriteBoolean(offer.CanGift);

        SerializeProducts(packet, offer);

        packet
            .WriteInteger(offer.ClubLevel)
            .WriteBoolean(offer.CanBundle)
            .WriteBoolean(false) // unknownBoolean
            .WriteString(string.Empty); // previewImage
    }

    public static void SerializeAsPurchased(IServerPacket packet, CatalogOfferSnapshot offer)
    {
        packet
            .WriteInteger(offer.Id)
            .WriteString(offer.LocalizationId)
            .WriteBoolean(offer.Rentable)
            .WriteInteger(offer.CostCredits)
            .WriteInteger(offer.CostCurrency)
            .WriteInteger(offer.ActivityPointType ?? 0)
            .WriteBoolean(offer.CanGift);

        SerializeProducts(packet, offer);

        packet.WriteInteger(offer.ClubLevel).WriteBoolean(offer.CanBundle);
    }

    /// <summary>
    /// What the offer gives. Habbo lists no products on a Builders Club membership or furni limit
    /// upgrade (read on its catalogue, 2026-12-25): the client knows them by their name keys, and
    /// the only club product it has is Habbo Club's.
    /// </summary>
    private static void SerializeProducts(IServerPacket packet, CatalogOfferSnapshot offer)
    {
        var products = offer
            .Products.Where(x => x.SubscriptionType != SubscriptionType.BuildersClub)
            .ToList();

        packet.WriteInteger(products.Count);

        foreach (var product in products)
            CatalogProductSerializer.Serialize(packet, product);
    }
}
