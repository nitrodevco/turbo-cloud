using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Users;

internal class BlockUserUpdateMessageComposerSerializer(int header)
    : AbstractSerializer<BlockUserUpdateMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, BlockUserUpdateMessageComposer message)
    {
        packet.WriteInteger((int)message.Result);
        packet.WriteInteger(message.UserId);
    }
}
