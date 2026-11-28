using System.Collections.Immutable;
using Turbo.Primitives.Packets;

namespace Turbo.Revisions.Revision20260909.Serializers.Marketplace.Data;

/// <summary>
/// The offers a take-back answered for, then whether it worked: taking back all public offers
/// (Flash parser <c>_-21H</c>) and taking back a private one (client build 116) share it.
/// </summary>
internal static class MarketplaceOfferIdsSerializer
{
    public static void Serialize(IServerPacket packet, ImmutableArray<int> offerIds, bool success)
    {
        packet.WriteInteger(offerIds.Length);

        foreach (var offerId in offerIds)
            packet.WriteInteger(offerId);

        packet.WriteBoolean(success);
    }
}
