using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Users;

internal class IgnoreResultMessageComposerSerializer(int header)
    : AbstractSerializer<IgnoreResultMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, IgnoreResultMessageComposer message)
    {
        packet.WriteInteger((int)message.Result).WriteInteger(message.IgnoredUserId);
    }
}
