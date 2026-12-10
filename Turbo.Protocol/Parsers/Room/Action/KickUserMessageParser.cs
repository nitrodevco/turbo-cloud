using Turbo.Primitives.Messages.Incoming.Room.Action;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Room.Action;

internal class KickUserMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new KickUserMessage { UserId = packet.PopInt() };
}
