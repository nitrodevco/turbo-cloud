using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Room.Engine.Data;

namespace Turbo.Protocol.Serializers.Room.Engine;

internal class ObjectsDataUpdateMessageComposerSerializer(int header)
    : AbstractSerializer<ObjectsDataUpdateMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        ObjectsDataUpdateMessageComposer message
    )
    {
        packet.WriteInteger(message.StuffDatas.Count);

        foreach (var (itemId, stuffData) in message.StuffDatas)
        {
            packet.WriteInteger((int)itemId);

            StuffDataSnapshotSerializer.Serialize(packet, stuffData);
        }
    }
}
