using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Users;

internal class GroupInvitationModeMessageComposerSerializer(int header)
    : AbstractSerializer<GroupInvitationModeMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        GroupInvitationModeMessageComposer message
    )
    {
        packet.WriteInteger((int)message.Result).WriteInteger((int)message.Mode);
    }
}
