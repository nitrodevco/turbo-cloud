using Turbo.Primitives.Messages.Outgoing.Recycler;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Recycler;

/// <summary>The client's <c>RecyclerStatusMessageParser</c>: the status, then the cool down in seconds.</summary>
internal class RecyclerStatusMessageComposerSerializer(int header)
    : AbstractSerializer<RecyclerStatusMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, RecyclerStatusMessageComposer message)
    {
        packet.WriteInteger((int)message.Status.Status).WriteInteger(message.Status.TimeoutSeconds);
    }
}
