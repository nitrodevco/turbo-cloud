using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Users;

internal class SetGroupInvitationModeMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new SetGroupInvitationModeMessage { Mode = (GuildInvitationModeType)packet.PopInt() };
}
