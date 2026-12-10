using Turbo.Primitives.Messages.Incoming.Habbicons;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Habbicons;

internal class BuyHabbiconMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new BuyHabbiconMessage { HabbiconId = packet.PopInt() };
}
