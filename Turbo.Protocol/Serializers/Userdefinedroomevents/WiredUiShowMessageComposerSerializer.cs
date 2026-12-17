using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Userdefinedroomevents.Data;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents;

internal class WiredUiShowMessageComposerSerializer(int header)
    : AbstractSerializer<WiredUiShowMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, WiredUiShowMessageComposer message) =>
        WiredUiSerializer.Serialize(packet, message.Ui);
}
