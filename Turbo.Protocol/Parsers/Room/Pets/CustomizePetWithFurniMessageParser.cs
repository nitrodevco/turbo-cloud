using Turbo.Primitives.Messages.Incoming.Room.Pets;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Room.Pets;

internal class CustomizePetWithFurniMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new CustomizePetWithFurniMessage { ObjectId = packet.PopInt(), PetId = packet.PopInt() };
}
