using Turbo.Primitives.Messages.Incoming.Inventory.Trading;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Inventory.Trading;

internal class ConfirmDeclineTradingMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new ConfirmDeclineTradingMessage();
}
