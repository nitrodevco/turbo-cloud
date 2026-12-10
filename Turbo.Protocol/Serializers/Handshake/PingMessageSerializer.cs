using Turbo.Primitives.Messages.Outgoing.Handshake;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Handshake;

internal class PingMessageSerializer(int header) : AbstractSerializer<PingMessage>(header)
{
    protected override void Serialize(IServerPacket packet, PingMessage message)
    {
        //
    }
}
