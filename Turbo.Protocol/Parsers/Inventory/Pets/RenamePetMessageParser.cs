using Turbo.Primitives.Messages.Incoming.Inventory.Pets;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Inventory.Pets;

internal class RenamePetMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new RenamePetMessage { PetId = packet.PopInt(), Name = packet.PopString() };
}
