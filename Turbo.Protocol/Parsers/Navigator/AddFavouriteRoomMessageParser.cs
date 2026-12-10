using Turbo.Primitives.Messages.Incoming.Navigator;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Navigator;

internal class AddFavouriteRoomMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new AddFavouriteRoomMessage { RoomId = packet.PopInt() };
}
