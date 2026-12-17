using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Userdefinedroomevents.Data;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents;

internal class WiredUiEditorMessageComposerSerializer(int header)
    : AbstractSerializer<WiredUiEditorMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, WiredUiEditorMessageComposer message) =>
        WiredUiSerializer.Serialize(packet, message.Ui);
}
