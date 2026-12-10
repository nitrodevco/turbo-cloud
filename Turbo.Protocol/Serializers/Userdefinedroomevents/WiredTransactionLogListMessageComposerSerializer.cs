using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Userdefinedroomevents.Data;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents;

internal class WiredTransactionLogListMessageComposerSerializer(int header)
    : AbstractSerializer<WiredTransactionLogListMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        WiredTransactionLogListMessageComposer message
    )
    {
        WiredTransactionLogListSerializer.Serialize(packet, message.LogList);
    }
}
