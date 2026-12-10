using Turbo.Primitives.Messages.Incoming.Room.Avatar;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Room.Avatar;

internal class ChangeMottoMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new ChangeMottoMessage { Text = packet.PopString() };
}
