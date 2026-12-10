using Turbo.Primitives.Messages.Incoming.Moderator;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Moderator;

internal class ModKickMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet)
    {
        var userId = packet.PopInt();
        var message = packet.PopString();
        var topicId = packet.PopInt();

        return new ModKickMessage
        {
            UserId = userId,
            Message = message,
            TopicId = topicId,
            IssueId = packet.End ? -1 : packet.PopInt(),
        };
    }
}
