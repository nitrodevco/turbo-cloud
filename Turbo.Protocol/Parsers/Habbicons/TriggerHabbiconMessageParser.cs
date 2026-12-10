using Turbo.Primitives.Messages.Incoming.Habbicons;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Habbicons;

internal class TriggerHabbiconMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new TriggerHabbiconMessage { HabbiconId = packet.PopInt() };
}
