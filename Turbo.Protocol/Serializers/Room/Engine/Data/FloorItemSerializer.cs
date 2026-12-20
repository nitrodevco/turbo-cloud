using Turbo.Primitives.Packets;
using Turbo.Primitives.Rooms.Snapshots.Furniture;

namespace Turbo.Protocol.Serializers.Room.Engine.Data;

internal class FloorItemSerializer
{
    public static void Serialize(IServerPacket packet, RoomFloorItemSnapshot item)
    {
        packet
            .WriteInteger(item.ObjectId)
            .WriteInteger(item.DefinitionId)
            .WriteInteger(item.X)
            .WriteInteger(item.Y)
            .WriteInteger((int)item.Rotation)
            .WriteString(item.Z.ToString())
            .WriteString(item.StackHeight.ToString())
            .WriteInteger(item.Extra);

        StuffDataSnapshotSerializer.Serialize(packet, item.StuffData);

        packet
            .WriteInteger(-1) // expiration
            .WriteInteger((int)item.UsagePolicy)
            .WriteInteger(item.OwnerId);

        if (item.DefinitionId < 0)
            packet.WriteString(string.Empty); // static class
    }
}
