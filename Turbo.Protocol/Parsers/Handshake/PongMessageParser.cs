using Turbo.Primitives.Messages.Incoming.Handshake;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Handshake;

internal class PongMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new PongMessage();
}
