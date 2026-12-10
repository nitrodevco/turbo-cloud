using Turbo.Primitives.Messages.Incoming.Catalog;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Catalog;

internal class GetSeasonalCalendarDailyOfferMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new GetSeasonalCalendarDailyOfferMessage();
}
