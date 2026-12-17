using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents;

internal class WiredUiInputResultMessageComposerSerializer(int header)
    : AbstractSerializer<WiredUiInputResultMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        WiredUiInputResultMessageComposer message
    )
    {
        packet
            .WriteInteger(message.FurniId)
            .WriteInteger(message.RequestId)
            .WriteString(message.Input)
            .WriteInteger((int)message.Result)
            .WriteString(message.Value);
    }
}
