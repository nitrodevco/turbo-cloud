using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents;

internal class WiredTradeCompletedMessageComposerSerializer(int header)
    : AbstractSerializer<WiredTradeCompletedMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        WiredTradeCompletedMessageComposer message
    ) { }
}
