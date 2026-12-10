using Turbo.Primitives.Messages.Incoming.Habbicons;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Habbicons;

internal class GetHabbiconShopDataMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new GetHabbiconShopDataMessage();
}
