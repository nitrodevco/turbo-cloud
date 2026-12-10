using Turbo.Primitives.Messages.Outgoing.Inventory.Bots;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Bots.Data;

namespace Turbo.Protocol.Serializers.Inventory.Bots;

internal class BotInventoryEventMessageComposerSerializer(int header)
    : AbstractSerializer<BotInventoryEventMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        BotInventoryEventMessageComposer message
    )
    {
        packet.WriteInteger(message.Bots.Length);

        foreach (var bot in message.Bots)
            BotDataSerializer.Serialize(packet, bot);
    }
}
