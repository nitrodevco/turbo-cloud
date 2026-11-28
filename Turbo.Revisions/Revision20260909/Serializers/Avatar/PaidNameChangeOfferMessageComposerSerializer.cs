using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Packets;

namespace Turbo.Revisions.Revision20260909.Serializers.Avatar;

internal class PaidNameChangeOfferMessageComposerSerializer(int header)
    : AbstractSerializer<PaidNameChangeOfferMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        PaidNameChangeOfferMessageComposer message
    )
    {
        var offer = message.Offer;

        packet
            .WriteInteger(offer.CooldownDays)
            .WriteInteger(offer.ReservedNamesLimit)
            .WriteInteger(offer.CreditsPrice)
            .WriteInteger(offer.ActivityPointsPrice)
            .WriteInteger(offer.ActivityPointType)
            .WriteBoolean(offer.Banned);
    }
}
