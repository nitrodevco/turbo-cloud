using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Users;

internal class BlockUserMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new BlockUserMessage { PlayerId = packet.PopInt() };
}
