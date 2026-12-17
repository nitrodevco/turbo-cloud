using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Users;

internal class GroupInviteResultMessageComposerSerializer(int header)
    : AbstractSerializer<GroupInviteResultMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        GroupInviteResultMessageComposer message
    )
    {
        packet
            .WriteInteger(message.GuildId)
            .WriteInteger(message.PlayerId)
            .WriteInteger((int)message.Result);
    }
}
