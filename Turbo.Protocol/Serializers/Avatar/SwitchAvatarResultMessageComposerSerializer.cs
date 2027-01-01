using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Players.Enums;

namespace Turbo.Protocol.Serializers.Avatar;

internal class SwitchAvatarResultMessageComposerSerializer(int header)
    : AbstractSerializer<SwitchAvatarResultMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        SwitchAvatarResultMessageComposer message
    )
    {
        packet.WriteInteger(message.RequestId);
        packet.WriteString(message.Status.ToLegacyString());
        packet.WriteString(message.Ticket);
    }
}
