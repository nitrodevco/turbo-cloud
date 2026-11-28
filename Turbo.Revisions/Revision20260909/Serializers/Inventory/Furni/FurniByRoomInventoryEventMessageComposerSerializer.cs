using Turbo.Primitives.Messages.Outgoing.Inventory.Furni;
using Turbo.Primitives.Packets;

namespace Turbo.Revisions.Revision20260909.Serializers.Inventory.Furni;

internal class FurniByRoomInventoryEventMessageComposerSerializer(int header)
    : AbstractSerializer<FurniByRoomInventoryEventMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        FurniByRoomInventoryEventMessageComposer message
    )
    {
        packet.WriteInteger(message.Rooms.Length);

        foreach (var room in message.Rooms)
        {
            packet
                .WriteInteger(room.RoomId)
                .WriteString(room.RoomName)
                .WriteString(room.OwnerName)
                .WriteInteger((int)room.DoorMode)
                .WriteInteger(room.FurnitureCount);
        }
    }
}
