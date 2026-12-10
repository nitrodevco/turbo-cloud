using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Users;

internal class GuildMemberFurniCountInHQMessageComposerSerializer(int header)
    : AbstractSerializer<GuildMemberFurniCountInHQMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        GuildMemberFurniCountInHQMessageComposer message
    ) => packet.WriteInteger(message.PlayerId).WriteInteger(message.FurniCount);
}
