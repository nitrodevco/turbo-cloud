using Turbo.Primitives.Messages.Incoming.Inventory.Furni;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Inventory.Furni;

internal class PickUpAllItemsFromRoomMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new PickUpAllItemsFromRoomMessage { RoomId = packet.PopInt() };
}
