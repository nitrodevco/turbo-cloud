using Turbo.Primitives.Messages.Incoming.Marketplace;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Revisions.Revision20260909.Parsers.Marketplace;

internal class BuyPrivateMarketplaceOfferMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new BuyPrivateMarketplaceOfferMessage { OfferId = packet.PopInt() };
}
