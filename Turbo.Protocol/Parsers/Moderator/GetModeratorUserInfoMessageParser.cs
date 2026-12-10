using Turbo.Primitives.Messages.Incoming.Moderator;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Moderator;

internal class GetModeratorUserInfoMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new GetModeratorUserInfoMessage { UserId = packet.PopInt() };
}
