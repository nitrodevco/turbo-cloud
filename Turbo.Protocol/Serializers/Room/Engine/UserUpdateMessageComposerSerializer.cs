using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Rooms.Snapshots.Avatars;

namespace Turbo.Protocol.Serializers.Room.Engine;

/// <summary>
/// Where the room's users stand and what they are doing. <paramref name="avatarCollectibles"/>
/// is build 116's layout, in which each entry ends with one more integer.
/// </summary>
internal class UserUpdateMessageComposerSerializer(int header, bool avatarCollectibles = false)
    : AbstractSerializer<UserUpdateMessageComposer>(header)
{
    private readonly bool _avatarCollectibles = avatarCollectibles;

    protected override void Serialize(IServerPacket packet, UserUpdateMessageComposer message)
    {
        packet.WriteInteger(message.Avatars.Length);

        foreach (var avatar in message.Avatars)
        {
            packet
                .WriteInteger(avatar.ObjectId)
                .WriteInteger(avatar.X)
                .WriteInteger(avatar.Y)
                .WriteString(avatar.Z.ToString())
                .WriteInteger((int)avatar.HeadRotation)
                .WriteInteger((int)avatar.BodyRotation)
                .WriteInteger((int)avatar.JumpPower)
                .WriteString(avatar.Status);

            // What a real user is to the group whose homeroom the room is; build 116 reads the
            // integer and keeps nothing of it, build 140 keeps it. Nothing in the client ties it
            // to avatar_collectibles: it is written under that feature so that one name selects
            // build 116's layout of all the room's user packets.
            if (_avatarCollectibles)
                packet.WriteInteger(
                    avatar is RoomPlayerAvatarSnapshot player ? (int)player.HomeroomStanding : 0
                );
        }
    }
}
