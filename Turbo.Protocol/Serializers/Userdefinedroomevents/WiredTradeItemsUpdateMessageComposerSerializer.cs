using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Inventory.Trading.Data;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents;

internal class WiredTradeItemsUpdateMessageComposerSerializer(int header)
    : AbstractSerializer<WiredTradeItemsUpdateMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        WiredTradeItemsUpdateMessageComposer message
    )
    {
        packet.WriteInteger(message.FirstPlayerId).WriteInteger(message.FirstItems.Length);

        foreach (var item in message.FirstItems)
            TradeItemSerializer.Serialize(packet, item);

        packet
            .WriteInteger(message.FirstItems.Length)
            .WriteInteger(message.FirstCredits)
            .WriteInteger(message.SecondPlayerId)
            .WriteInteger(message.SecondItems.Length);

        foreach (var item in message.SecondItems)
            TradeItemSerializer.Serialize(packet, item);

        packet
            .WriteInteger(message.SecondItems.Length)
            .WriteInteger(message.SecondCredits)
            .WriteBoolean(message.CanAccept)
            .WriteInteger(message.Extra);
    }
}
