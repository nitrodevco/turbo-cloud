using Turbo.Primitives.Messages.Incoming.Quest;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Quest;

internal class OpenQuestTrackerMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new OpenQuestTrackerMessage();
}
