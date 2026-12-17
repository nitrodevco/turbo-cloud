using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents;

internal class WiredUiHideMessageComposerSerializer(int header)
    : AbstractSerializer<WiredUiHideMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, WiredUiHideMessageComposer message)
    {
        packet.WriteInteger(message.FurniId);
    }
}
