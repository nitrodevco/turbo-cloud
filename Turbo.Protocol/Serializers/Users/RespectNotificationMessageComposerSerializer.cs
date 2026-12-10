using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Users;

internal class RespectNotificationMessageComposerSerializer(int header)
    : AbstractSerializer<RespectNotificationMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        RespectNotificationMessageComposer message
    )
    {
        packet.WriteInteger(message.PlayerId).WriteInteger(message.RespectTotal);
    }
}
