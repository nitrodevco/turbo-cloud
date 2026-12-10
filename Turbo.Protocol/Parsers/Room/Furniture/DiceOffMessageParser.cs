using Turbo.Primitives.Messages.Incoming.Room.Furniture;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Room.Furniture;

internal class DiceOffMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new DiceOffMessage { ObjectId = packet.PopInt() };
}
