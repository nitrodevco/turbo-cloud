using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Userdefinedroomevents.Data;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents;

internal class WiredClickUserResponseMessageComposerSerializer(int header)
    : AbstractSerializer<WiredClickUserResponseMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        WiredClickUserResponseMessageComposer message
    )
    {
        packet.WriteInteger(message.ObjectId).WriteBoolean(message.OpenMenu);
        WiredContextMenuSerializer.Serialize(packet, message.Options);
    }
}
