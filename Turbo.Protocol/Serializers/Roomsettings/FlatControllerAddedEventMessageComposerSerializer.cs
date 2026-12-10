using Turbo.Primitives.Messages.Outgoing.Roomsettings;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Roomsettings;

internal class FlatControllerAddedEventMessageComposerSerializer(int header)
    : AbstractSerializer<FlatControllerAddedEventMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        FlatControllerAddedEventMessageComposer message
    )
    {
        packet
            .WriteInteger(message.RoomId)
            .WriteInteger(message.Controller.PlayerId)
            .WriteString(message.Controller.Name);
    }
}
