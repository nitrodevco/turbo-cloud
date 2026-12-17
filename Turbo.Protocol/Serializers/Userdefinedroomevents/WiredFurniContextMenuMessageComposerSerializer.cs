using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Userdefinedroomevents.Data;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents;

internal class WiredFurniContextMenuMessageComposerSerializer(int header)
    : AbstractSerializer<WiredFurniContextMenuMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        WiredFurniContextMenuMessageComposer message
    )
    {
        packet.WriteInteger(message.FurniId);
        WiredContextMenuSerializer.Serialize(packet, message.Options);
    }
}
