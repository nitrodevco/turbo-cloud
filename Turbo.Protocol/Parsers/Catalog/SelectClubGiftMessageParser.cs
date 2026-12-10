using Turbo.Primitives.Messages.Incoming.Catalog;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Catalog;

internal class SelectClubGiftMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new SelectClubGiftMessage { ProductCode = packet.PopString() };
}
