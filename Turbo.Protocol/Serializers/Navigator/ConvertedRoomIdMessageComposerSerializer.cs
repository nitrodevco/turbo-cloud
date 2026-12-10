using Turbo.Primitives.Messages.Outgoing.Navigator;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Navigator;

internal class ConvertedRoomIdMessageComposerSerializer(int header)
    : AbstractSerializer<ConvertedRoomIdMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, ConvertedRoomIdMessageComposer message)
    {
        packet.WriteString(message.GlobalId).WriteInteger(message.ConvertedId);
    }
}
