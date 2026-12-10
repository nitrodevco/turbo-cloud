using Turbo.Primitives.Messages.Incoming.Room.Pets;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Room.Pets;

internal class PetSelectedMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new PetSelectedMessage { PetId = packet.PopInt() };
}
