using Turbo.Primitives.Messages.Outgoing.Inventory.Furni;
using Turbo.Primitives.Packets;

namespace Turbo.Revisions.Revision20260909.Serializers.Inventory.Furni;

internal class PickUpAllItemsFromRoomResultEventMessageComposerSerializer(int header)
    : AbstractSerializer<PickUpAllItemsFromRoomResultEventMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        PickUpAllItemsFromRoomResultEventMessageComposer message
    )
    {
        packet.WriteInteger(message.RoomId).WriteBoolean(message.Success);
    }
}
