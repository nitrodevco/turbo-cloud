using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Players.Enums;

namespace Turbo.Protocol.Serializers.Notifications;

internal class ElementPointerMessageComposerSerializer(int header)
    : AbstractSerializer<ElementPointerMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, ElementPointerMessageComposer message)
    {
        packet.WriteString(message.Element.ToKey());
    }
}
