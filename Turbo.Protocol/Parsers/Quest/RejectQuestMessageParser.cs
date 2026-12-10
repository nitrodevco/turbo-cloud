using Turbo.Primitives.Messages.Incoming.Quest;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Quest;

internal class RejectQuestMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new RejectQuestMessage { QuestId = packet.PopInt() };
}
