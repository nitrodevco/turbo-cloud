using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents;

internal class WiredPlaySampleMessageComposerSerializer(int header)
    : AbstractSerializer<WiredPlaySampleMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, WiredPlaySampleMessageComposer message)
    {
        packet.WriteInteger(message.RoomId).WriteInteger(message.SampleId);
    }
}
