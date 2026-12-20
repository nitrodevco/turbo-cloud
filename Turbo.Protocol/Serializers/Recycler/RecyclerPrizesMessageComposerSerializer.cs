using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Messages.Outgoing.Recycler;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Recycler;

/// <summary>
/// The client's <c>RecyclerPrizesMessageParser</c>: per level (<c>PrizeLevelMessageData</c>) its
/// id, its odds and its prizes, and per prize (<c>PrizeMessageData</c>) the product code, the
/// number of products, then for a single product its type and furni id. A count above one makes
/// the client read a deal's sub products instead; every prize here is one furni.
/// </summary>
internal class RecyclerPrizesMessageComposerSerializer(int header)
    : AbstractSerializer<RecyclerPrizesMessageComposer>(header)
{
    private const int SINGLE_PRODUCT = 1;

    protected override void Serialize(IServerPacket packet, RecyclerPrizesMessageComposer message)
    {
        packet.WriteInteger(message.Levels.Length);

        foreach (var level in message.Levels)
        {
            packet
                .WriteInteger(level.Level)
                .WriteInteger(level.Odds)
                .WriteInteger(level.Prizes.Length);

            foreach (var prize in level.Prizes)
                packet
                    .WriteString(prize.ProductCode)
                    .WriteInteger(SINGLE_PRODUCT)
                    .WriteString(prize.ProductType.ToLegacyString())
                    .WriteInteger(prize.DefinitionId);
        }
    }
}
