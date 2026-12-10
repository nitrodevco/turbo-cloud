using Turbo.Primitives.Messages.Incoming.Navigator;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Navigator;

internal class RemoveOwnRoomRightsRoomMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new RemoveOwnRoomRightsRoomMessage { RoomId = packet.PopInt() };
}
