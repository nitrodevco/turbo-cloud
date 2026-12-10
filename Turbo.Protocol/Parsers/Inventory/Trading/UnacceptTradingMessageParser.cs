using Turbo.Primitives.Messages.Incoming.Inventory.Trading;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Inventory.Trading;

internal class UnacceptTradingMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new UnacceptTradingMessage();
}
