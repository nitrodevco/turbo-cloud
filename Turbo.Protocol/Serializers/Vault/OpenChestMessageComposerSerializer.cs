using Turbo.Primitives.Messages.Outgoing.Vault;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Vault;

internal class OpenChestMessageComposerSerializer(int header)
    : AbstractSerializer<OpenChestMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, OpenChestMessageComposer message)
    {
        packet.WriteInteger(message.ChestId);
    }
}
