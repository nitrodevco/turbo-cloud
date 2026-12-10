using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Room.Engine.Data;

namespace Turbo.Protocol.Serializers.Room.Engine;

internal class ItemsMessageComposerSerializer(int header)
    : AbstractSerializer<ItemsMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, ItemsMessageComposer message)
    {
        OwnerNamesSerializer.Serialize(packet, message.OwnerNames);

        packet.WriteInteger(message.WallItems.Length);

        foreach (var item in message.WallItems)
        {
            WallItemSerializer.Serialize(packet, item);
        }
    }
}
