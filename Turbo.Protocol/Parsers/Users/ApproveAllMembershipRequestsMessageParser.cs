using Turbo.Primitives.Guilds;
using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Users;

internal class ApproveAllMembershipRequestsMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new ApproveAllMembershipRequestsMessage { GuildId = GuildId.Parse(packet.PopInt()) };
}
