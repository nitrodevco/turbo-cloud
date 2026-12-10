using Turbo.Primitives.Messages.Incoming.Room.Session;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Protocol.Parsers.Room.Session;

internal class ChangeQueueMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new ChangeQueueMessage { Target = (RoomQueueTargetType)packet.PopInt() };
}
