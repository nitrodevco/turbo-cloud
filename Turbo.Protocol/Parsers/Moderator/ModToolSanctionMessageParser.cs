using Turbo.Primitives.Messages.Incoming.Moderator;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Moderator;

internal class ModToolSanctionMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new ModToolSanctionMessage
        {
            IssueId = packet.PopInt(),
            AccountId = packet.PopInt(),
            TopicId = packet.PopInt(),
        };
}
