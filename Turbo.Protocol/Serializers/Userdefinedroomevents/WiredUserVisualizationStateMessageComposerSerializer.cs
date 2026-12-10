using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Userdefinedroomevents.Data;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents;

/// <summary>Flash <c>WiredUserVisualizationStateMessageParser</c>: the transparencies, then the highlights.</summary>
internal class WiredUserVisualizationStateMessageComposerSerializer(int header)
    : AbstractSerializer<WiredUserVisualizationStateMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        WiredUserVisualizationStateMessageComposer message
    ) =>
        WiredVisualizationSerializer.SerializeState(
            packet,
            message.Transparencies,
            message.Highlights
        );
}
