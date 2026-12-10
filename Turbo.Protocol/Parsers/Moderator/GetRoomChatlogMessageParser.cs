using Turbo.Primitives.Messages.Incoming.Moderator;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Moderator;

internal class GetRoomChatlogMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new GetRoomChatlogMessage { RoomType = packet.PopInt(), RoomId = packet.PopInt() };
}
