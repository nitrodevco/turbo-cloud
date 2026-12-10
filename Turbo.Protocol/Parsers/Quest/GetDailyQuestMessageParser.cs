using Turbo.Primitives.Messages.Incoming.Quest;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Quest;

internal class GetDailyQuestMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new GetDailyQuestMessage { Easy = packet.PopBoolean(), Index = packet.PopInt() };
}
