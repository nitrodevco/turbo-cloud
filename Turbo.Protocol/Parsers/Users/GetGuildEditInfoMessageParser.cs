using Turbo.Primitives.Guilds;
using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Users;

internal class GetGuildEditInfoMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new GetGuildEditInfoMessage { GuildId = GuildId.Parse(packet.PopInt()) };
}
