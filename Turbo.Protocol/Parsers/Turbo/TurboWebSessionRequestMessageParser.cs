using Turbo.Primitives.Messages.Incoming.Turbo;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Turbo;

internal class TurboWebSessionRequestMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new TurboWebSessionRequestMessage();
}
