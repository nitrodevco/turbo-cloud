using Turbo.Primitives.Guilds;
using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Users;

internal class CancelGroupInvitationMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new CancelGroupInvitationMessage
        {
            GuildId = GuildId.Parse(packet.PopInt()),
            InvitationId = packet.PopInt(),
        };
}
