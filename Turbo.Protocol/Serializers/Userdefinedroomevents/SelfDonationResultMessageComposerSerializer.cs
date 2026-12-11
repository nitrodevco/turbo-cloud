using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents;

internal class SelfDonationResultMessageComposerSerializer(int header)
    : AbstractSerializer<SelfDonationResultMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        SelfDonationResultMessageComposer message
    )
    {
        packet.WriteInteger((int)message.Result);
    }
}
