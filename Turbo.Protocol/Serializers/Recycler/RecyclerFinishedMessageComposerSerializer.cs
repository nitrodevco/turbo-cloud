using Turbo.Primitives.Messages.Outgoing.Recycler;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Recycler;

/// <summary>The client's <c>RecyclerFinishedMessageParser</c>: the status, then the prize's id.</summary>
internal class RecyclerFinishedMessageComposerSerializer(int header)
    : AbstractSerializer<RecyclerFinishedMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, RecyclerFinishedMessageComposer message)
    {
        packet.WriteInteger((int)message.Result.Status).WriteInteger(message.Result.PrizeId);
    }
}
