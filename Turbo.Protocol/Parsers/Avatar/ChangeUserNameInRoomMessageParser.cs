using Turbo.Primitives.Messages.Incoming.Avatar;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Avatar;

internal class ChangeUserNameInRoomMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new ChangeUserNameInRoomMessage { Name = packet.PopString() };
}
