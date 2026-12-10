using Turbo.Primitives.Messages.Outgoing.Room.Action;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Room.Action;

internal class UseObjectMessageComposerSerializer(int header)
    : AbstractSerializer<UseObjectMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, UseObjectMessageComposer message)
    {
        packet.WriteInteger(message.UserId).WriteInteger(message.ItemType);
    }
}
