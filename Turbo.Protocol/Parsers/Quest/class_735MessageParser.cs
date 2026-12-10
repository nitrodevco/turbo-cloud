using Turbo.Primitives.Messages.Incoming.Quest;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Quest;

internal class class_735MessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new class_735Message();
}
