using Turbo.Primitives.Messages.Incoming.Room.Action;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Room.Action;

internal class LetUserInMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new LetUserInMessage { Name = packet.PopString(), CanEnter = packet.PopBoolean() };
}
