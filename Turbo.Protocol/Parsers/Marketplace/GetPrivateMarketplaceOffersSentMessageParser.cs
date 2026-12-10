using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Messages.Incoming.Marketplace;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Marketplace;

/// <summary>"My private offers" asking for its list: no fields, the list named by the header.</summary>
internal class GetPrivateMarketplaceOffersSentMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new GetPrivateMarketplaceOffersMessage
        {
            Direction = MarketplacePrivateOfferDirectionType.Sent,
        };
}
