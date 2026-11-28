using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Packets;
using Turbo.Revisions.Revision20260909.Serializers.Room.Engine.Data;

namespace Turbo.Revisions.Revision20260909.Serializers.Room.Engine;

/// <summary>
/// The users of a room. <paramref name="avatarCollectibles"/> is the layout a client with
/// <c>avatar_collectibles</c> reads, in which a real user also carries what they wear that is a
/// collectible (<see cref="RoomAvatarSerializer.SerializePlayerAvatar"/>); pets and bots are the
/// same in both.
/// </summary>
internal class UsersMessageComposerSerializer(int header, bool avatarCollectibles = false)
    : AbstractSerializer<UsersMessageComposer>(header)
{
    private readonly bool _avatarCollectibles = avatarCollectibles;

    protected override void Serialize(IServerPacket packet, UsersMessageComposer message)
    {
        packet.WriteInteger(message.Avatars.Length);

        foreach (var avatar in message.Avatars)
        {
            RoomAvatarSerializer.Serialize(packet, avatar, _avatarCollectibles);
        }
    }
}
