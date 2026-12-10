using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Room.Engine.Data;

namespace Turbo.Protocol.Serializers.Room.Engine;

internal class ItemAddMessageComposerSerializer(int header)
    : AbstractSerializer<ItemAddMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, ItemAddMessageComposer message)
    {
        WallItemSerializer.Serialize(packet, message.WallItem);

        packet.WriteString(message.WallItem.OwnerName);
    }
}
