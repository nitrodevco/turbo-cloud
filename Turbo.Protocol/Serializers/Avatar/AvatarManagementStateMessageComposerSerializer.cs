using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Avatar;

internal class AvatarManagementStateMessageComposerSerializer(int header)
    : AbstractSerializer<AvatarManagementStateMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        AvatarManagementStateMessageComposer message
    )
    {
        packet.WriteString(message.AvatarId.ToString());
        packet.WriteBoolean(message.IsAvailable);
    }
}
