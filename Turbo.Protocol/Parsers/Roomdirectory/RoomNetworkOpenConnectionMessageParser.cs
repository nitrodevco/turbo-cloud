using Turbo.Primitives.Messages.Incoming.Roomdirectory;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Roomdirectory;

internal class RoomNetworkOpenConnectionMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new RoomNetworkOpenConnectionMessage
        {
            NetworkId = packet.PopInt(),
            HomeRoomId = packet.PopInt(),
        };
}
