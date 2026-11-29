using Turbo.Primitives.Messages.Outgoing.Room.Session;
using Turbo.Primitives.Packets;

namespace Turbo.Revisions.Revision20260909.Serializers.Room.Session;

internal class RoomQueueStatusMessageComposerSerializer(int header)
    : AbstractSerializer<RoomQueueStatusMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, RoomQueueStatusMessageComposer message)
    {
        packet.WriteInteger(message.RoomId).WriteInteger(message.Sets.Length);

        foreach (var set in message.Sets)
        {
            packet
                .WriteString(set.Name)
                .WriteInteger((int)set.Target)
                .WriteInteger(set.Lanes.Length);

            foreach (var lane in set.Lanes)
                packet.WriteString(lane.Type).WriteInteger(lane.Ahead);
        }
    }
}
