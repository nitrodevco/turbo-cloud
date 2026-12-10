using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Users;

internal class AccountSafetyLockStatusChangeMessageComposerSerializer(int header)
    : AbstractSerializer<AccountSafetyLockStatusChangeMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        AccountSafetyLockStatusChangeMessageComposer message
    )
    {
        packet.WriteInteger(message.Status);
    }
}
