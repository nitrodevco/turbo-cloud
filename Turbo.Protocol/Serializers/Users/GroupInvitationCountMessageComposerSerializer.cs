using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Users;

internal class GroupInvitationCountMessageComposerSerializer(int header)
    : AbstractSerializer<GroupInvitationCountMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        GroupInvitationCountMessageComposer message
    )
    {
        packet.WriteInteger(message.PendingCount);
    }
}
