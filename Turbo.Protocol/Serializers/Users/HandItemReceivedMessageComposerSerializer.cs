using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Users;

internal class HandItemReceivedMessageComposerSerializer(int header)
    : AbstractSerializer<HandItemReceivedMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, HandItemReceivedMessageComposer message)
    {
        packet.WriteInteger(message.GiverPlayerId).WriteInteger(message.HandItemType);
    }
}
