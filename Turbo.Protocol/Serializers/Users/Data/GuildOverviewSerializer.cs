using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Users.Data;

/// <summary>A group as the groups window's rows and an invitation carry it.</summary>
internal class GuildOverviewSerializer
{
    public static void Serialize(IServerPacket packet, GuildOverviewSnapshot guild) =>
        packet
            .WriteInteger(guild.GuildId)
            .WriteString(guild.Name)
            .WriteString(guild.Description)
            .WriteString(guild.BadgeCode)
            .WriteInteger(guild.MemberCount)
            .WriteInteger((int)guild.Role)
            .WriteInteger(guild.RoomId);
}
