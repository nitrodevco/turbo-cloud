using Turbo.Primitives.Messages.Outgoing.Inventory.Bots;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Inventory.Bots;

internal class BotRemovedFromInventoryEventMessageComposerSerializer(int header)
    : AbstractSerializer<BotRemovedFromInventoryEventMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        BotRemovedFromInventoryEventMessageComposer message
    )
    {
        packet.WriteInteger(message.BotId);
    }
}
