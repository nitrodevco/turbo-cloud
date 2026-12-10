using Turbo.Primitives.Messages.Incoming.Room.Furniture;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Room.Furniture;

internal class PlacePostItMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new PlacePostItMessage { ItemId = packet.PopInt(), Location = packet.PopString() };
}
