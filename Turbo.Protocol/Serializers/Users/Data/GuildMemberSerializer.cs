using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Texts;

namespace Turbo.Protocol.Serializers.Users.Data;

/// <summary>
/// One roster row. The member list, a membership request and a rank change all carry the same
/// five fields, so they share this. A row of the invited list ends with its invitation's id, and
/// only that one does: the client reads it for that rank alone.
/// </summary>
internal class GuildMemberSerializer
{
    public static void Serialize(IServerPacket packet, GuildMemberSnapshot member)
    {
        packet
            .WriteInteger((int)member.Rank)
            .WriteInteger(member.PlayerId)
            .WriteString(member.PlayerName)
            .WriteString(member.Figure)
            .WriteString(ClientDates.Format(member.MemberSince));

        if (member.Rank == GuildMemberRank.Invited)
            packet.WriteInteger(member.InvitationId);
    }
}
