using Turbo.Primitives.Messages.Outgoing.Advertisement;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Advertisement;

internal class RoomAdErrorEventMessageComposerSerializer(int header)
    : AbstractSerializer<RoomAdErrorEventMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, RoomAdErrorEventMessageComposer message)
    {
        packet.WriteInteger(message.ErrorCode).WriteString(message.FilteredText);
    }
}
