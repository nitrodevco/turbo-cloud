using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Packets;

namespace Turbo.Revisions.Revision20260909.Serializers.Room.Furniture;

internal class TeleportRelinkResultMessageComposerSerializer(int header)
    : AbstractSerializer<TeleportRelinkResultMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        TeleportRelinkResultMessageComposer message
    )
    {
        packet.WriteShort((short)message.Result);
    }
}
