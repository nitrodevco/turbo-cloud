using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;
using Turbo.Revisions.Revision20260909.Serializers.Pets.Data;

namespace Turbo.Revisions.Revision20260909.Serializers.Users;

/// <summary>
/// A pet was respected. The pet is written without where it is for every client: client build
/// 128 reads this packet's <c>PetData</c> with <c>includesRoom: false</c>, also with
/// <c>pet_inventory_locations</c>.
/// </summary>
internal class PetRespectNotificationEventMessageComposerSerializer(int header)
    : AbstractSerializer<PetRespectNotificationEventMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        PetRespectNotificationEventMessageComposer message
    )
    {
        packet.WriteInteger(message.Respect).WriteInteger(message.PetOwnerId);

        PetDataSerializer.Serialize(packet, message.Pet);
    }
}
