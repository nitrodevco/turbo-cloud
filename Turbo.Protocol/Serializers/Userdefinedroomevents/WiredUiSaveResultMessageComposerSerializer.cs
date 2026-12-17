using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents;

internal class WiredUiSaveResultMessageComposerSerializer(int header)
    : AbstractSerializer<WiredUiSaveResultMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        WiredUiSaveResultMessageComposer message
    )
    {
        packet.WriteInteger(message.FurniId).WriteInteger((int)message.Error);
    }
}
