using Turbo.Primitives.Messages.Incoming.Quest;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Quest;

internal class AcceptQuestMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new AcceptQuestMessage { QuestId = packet.PopInt() };
}
