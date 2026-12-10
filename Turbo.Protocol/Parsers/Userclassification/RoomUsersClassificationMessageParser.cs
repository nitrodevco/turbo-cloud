using Turbo.Primitives.Messages.Incoming.Userclassification;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Userclassification;

internal class RoomUsersClassificationMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new RoomUsersClassificationMessage { Classification = packet.PopString() };
}
