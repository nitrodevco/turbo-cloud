using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Users.Data;

namespace Turbo.Protocol.Serializers.Users;

internal class GroupInvitationActionResultMessageComposerSerializer(int header)
    : AbstractSerializer<GroupInvitationActionResultMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        GroupInvitationActionResultMessageComposer message
    )
    {
        packet
            .WriteInteger(message.InvitationId)
            .WriteInteger(message.GuildId)
            .WriteInteger((int)message.Action)
            .WriteInteger((int)message.Result)
            .WriteBoolean(message.StillPending)
            .WriteBoolean(message.PendingCount is not null);

        if (message.PendingCount is { } pendingCount)
            packet.WriteInteger(pendingCount);

        packet.WriteBoolean(message.Guild is not null);

        if (message.Guild is { } guild)
            GuildOverviewSerializer.Serialize(packet, guild);
    }
}
