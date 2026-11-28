using Turbo.Primitives.Messages.Incoming.Marketplace;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Revisions.Revision20260909.Parsers.Marketplace;

internal class CancelPrivateMarketplaceOfferMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new CancelPrivateMarketplaceOfferMessage { OfferId = packet.PopInt() };
}
