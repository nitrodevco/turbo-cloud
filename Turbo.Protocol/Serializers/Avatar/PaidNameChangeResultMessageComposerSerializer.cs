using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Avatar;

internal class PaidNameChangeResultMessageComposerSerializer(int header)
    : AbstractSerializer<PaidNameChangeResultMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        PaidNameChangeResultMessageComposer message
    )
    {
        packet.WriteShort((short)message.Result).WriteString(message.Name);
    }
}
