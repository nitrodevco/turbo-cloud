using Turbo.Primitives.Guilds;
using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Users;

internal class GetHabboGroupDetailsMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new GetHabboGroupDetailsMessage
        {
            GuildId = GuildId.Parse(packet.PopInt()),
            OpenDetails = packet.PopBoolean(),
        };
}
