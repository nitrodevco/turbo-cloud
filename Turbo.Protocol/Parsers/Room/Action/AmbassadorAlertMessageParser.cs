using Turbo.Primitives.Messages.Incoming.Room.Action;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Room.Action;

internal class AmbassadorAlertMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new AmbassadorAlertMessage { UserId = packet.PopInt() };
}
