using Turbo.Primitives.Messages.Incoming.Moderator;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Moderator;

internal class GetUserChatlogMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new GetUserChatlogMessage { UserId = packet.PopInt() };
}
