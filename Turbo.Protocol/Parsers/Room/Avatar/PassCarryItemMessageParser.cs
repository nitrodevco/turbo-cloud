using Turbo.Primitives.Messages.Incoming.Room.Avatar;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Room.Avatar;

internal class PassCarryItemMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new PassCarryItemMessage { TargetId = packet.PopInt() };
}
