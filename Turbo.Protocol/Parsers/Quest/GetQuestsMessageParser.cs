using Turbo.Primitives.Messages.Incoming.Quest;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Quest;

internal class GetQuestsMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new GetQuestsMessage();
}
