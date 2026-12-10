using Turbo.Primitives.Messages.Incoming.Moderator;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Moderator;

internal class GetModeratorRoomInfoMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new GetModeratorRoomInfoMessage { RoomId = packet.PopInt() };
}
