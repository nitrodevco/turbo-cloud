using Turbo.Primitives.Messages.Outgoing.Sound;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Sound;

internal class UserSongDisksInventoryMessageComposerSerializer(int header)
    : AbstractSerializer<UserSongDisksInventoryMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        UserSongDisksInventoryMessageComposer message
    )
    {
        packet.WriteInteger(message.Disks.Length);

        foreach (var disk in message.Disks)
            packet.WriteInteger(disk.DiskId).WriteInteger(disk.SongId);
    }
}
