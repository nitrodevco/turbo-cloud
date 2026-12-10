using Turbo.Primitives.Messages.Outgoing.Camera;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Camera;

internal class InitCameraMessageComposerSerializer(int header)
    : AbstractSerializer<InitCameraMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, InitCameraMessageComposer message)
    {
        packet.WriteInteger(message.CreditPrice);
        packet.WriteInteger(message.DucketPrice);
        packet.WriteInteger(message.PublishDucketPrice);
    }
}
