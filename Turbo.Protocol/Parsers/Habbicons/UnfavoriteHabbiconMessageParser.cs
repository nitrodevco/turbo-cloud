using Turbo.Primitives.Messages.Incoming.Habbicons;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Habbicons;

internal class UnfavoriteHabbiconMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new UnfavoriteHabbiconMessage { HabbiconId = packet.PopInt() };
}
