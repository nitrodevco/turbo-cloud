using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Users.Data;

namespace Turbo.Protocol.Serializers.Users;

internal class GuildCreationInfoMessageComposerSerializer(int header)
    : AbstractSerializer<GuildCreationInfoMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        GuildCreationInfoMessageComposer message
    )
    {
        var info = message.CreationInfo;

        packet.WriteInteger(info.CostInCredits);

        GuildRoomOptionSerializer.Serialize(packet, info.OwnedRooms);
        GuildBadgePartSerializer.Serialize(packet, info.BadgeParts);
    }
}
