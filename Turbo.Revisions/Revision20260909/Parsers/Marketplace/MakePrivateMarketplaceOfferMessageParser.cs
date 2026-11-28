using Turbo.Primitives.Messages.Incoming.Marketplace;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Revisions.Revision20260909.Parsers.Marketplace;

/// <summary>The public posting's layout (<see cref="MakeOfferMessageParser"/>), then the friend's id.</summary>
internal class MakePrivateMarketplaceOfferMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet)
    {
        var price = packet.PopInt();
        var furniType = packet.PopInt();
        var refs = packet.PopList(
            bytesPerItem: 4,
            p => p.PopInt(),
            MakeOfferMessageParser.MAX_ITEMS
        );

        return new MakePrivateMarketplaceOfferMessage
        {
            Price = price,
            FurniType = furniType,
            ItemRefs = [.. refs],
            RecipientId = packet.PopInt(),
        };
    }
}
