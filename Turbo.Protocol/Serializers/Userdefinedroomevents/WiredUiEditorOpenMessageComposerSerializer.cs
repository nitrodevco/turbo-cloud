using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents;

internal class WiredUiEditorOpenMessageComposerSerializer(int header)
    : AbstractSerializer<WiredUiEditorOpenMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        WiredUiEditorOpenMessageComposer message
    )
    {
        packet.WriteInteger(message.FurniId);
    }
}
