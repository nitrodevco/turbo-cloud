using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Users;

internal class RespondGroupInvitationMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new RespondGroupInvitationMessage
        {
            InvitationId = packet.PopInt(),
            Response = (GuildInvitationActionType)packet.PopInt(),
        };
}
