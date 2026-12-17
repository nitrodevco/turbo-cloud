using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Players;

namespace Turbo.Protocol.Parsers.Users;

internal class InviteRoomUserToGroupMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new InviteRoomUserToGroupMessage { PlayerId = PlayerId.Parse(packet.PopInt()) };
}
