using Turbo.Primitives.Messages.Incoming.Room.Furniture;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Room.Furniture;

internal class RentableSpaceCancelRentMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new RentableSpaceCancelRentMessage { ObjectId = packet.PopInt() };
}
