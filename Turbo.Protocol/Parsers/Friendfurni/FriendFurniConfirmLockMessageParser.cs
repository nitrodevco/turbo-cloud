using Turbo.Primitives.Messages.Incoming.Friendfurni;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Friendfurni;

internal class FriendFurniConfirmLockMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new FriendFurniConfirmLockMessage
        {
            ObjectId = packet.PopInt(),
            Confirmed = packet.PopBoolean(),
        };
}
