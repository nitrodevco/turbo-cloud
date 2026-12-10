using Turbo.Primitives.Messages.Outgoing.Vault;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Vault;

internal class ChestPreferencesUpdateSuccessMessageComposerSerializer(int header)
    : AbstractSerializer<ChestPreferencesUpdateSuccessMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        ChestPreferencesUpdateSuccessMessageComposer message
    )
    {
        packet.WriteInteger(message.ChestId).WriteBoolean(message.IsNotificationPreferences);
    }
}
