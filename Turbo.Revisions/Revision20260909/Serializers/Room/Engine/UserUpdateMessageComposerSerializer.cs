using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Packets;

namespace Turbo.Revisions.Revision20260909.Serializers.Room.Engine;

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

            // Build 116's UserUpdateMessageParser reads an integer after the status and keeps
            // nothing of it, so what it stands for is not known. Nothing in the client ties it
            // to avatar_collectibles either: it is written under that feature so that one name
            // selects build 116's layout of all the room's user packets.
            if (_avatarCollectibles)
                packet.WriteInteger(0);
        }
    }
}
