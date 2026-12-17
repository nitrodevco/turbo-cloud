using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Users;

internal class GetGroupsOverviewMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new GetGroupsOverviewMessage
        {
            RequestId = packet.PopInt(),
            Category = (GuildOverviewCategoryType)packet.PopInt(),
            PageIndex = packet.PopInt(),
            PageSize = packet.PopInt(),
            Query = packet.PopString(),
        };
}
