using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Users.Data;

namespace Turbo.Protocol.Serializers.Users;

internal class GroupInvitationUpdateMessageComposerSerializer(int header)
    : AbstractSerializer<GroupInvitationUpdateMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        GroupInvitationUpdateMessageComposer message
    )
    {
        // A new invitation without its group could not be drawn: it is said to be gone instead.
        var guild = message.ChangeType == GuildInvitationChangeType.Added ? message.Guild : null;

        packet
            .WriteInteger(
                (int)(
                    guild is null
                        ? GuildInvitationChangeType.Removed
                        : GuildInvitationChangeType.Added
                )
            )
            .WriteInteger(message.InvitationId)
            .WriteInteger(message.GuildId)
            .WriteInteger(message.PendingCount);

        if (guild is null)
            return;

        packet.WriteInteger(message.RoomId);

        GuildOverviewSerializer.Serialize(packet, guild);

        packet.WriteInteger(message.InviterId).WriteString(message.InviterName);
    }
}
