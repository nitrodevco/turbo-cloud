using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Users;

internal class GuildCreatedMessageComposerSerializer(int header)
    : AbstractSerializer<GuildCreatedMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, GuildCreatedMessageComposer message) =>
        packet.WriteInteger(message.RoomId).WriteInteger(message.GuildId);
}
