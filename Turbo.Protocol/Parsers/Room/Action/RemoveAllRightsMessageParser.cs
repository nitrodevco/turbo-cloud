using Turbo.Primitives.Messages.Incoming.Room.Action;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Room.Action;

internal class RemoveAllRightsMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new RemoveAllRightsMessage { RoomId = packet.PopInt() };
}
