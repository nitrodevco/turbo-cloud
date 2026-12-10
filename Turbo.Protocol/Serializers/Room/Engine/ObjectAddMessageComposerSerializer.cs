using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Room.Engine.Data;

namespace Turbo.Protocol.Serializers.Room.Engine;

internal class ObjectAddMessageComposerSerializer(int header)
    : AbstractSerializer<ObjectAddMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, ObjectAddMessageComposer message)
    {
        FloorItemSerializer.Serialize(packet, message.FloorItem);

        packet.WriteString(message.FloorItem.OwnerName);
    }
}
