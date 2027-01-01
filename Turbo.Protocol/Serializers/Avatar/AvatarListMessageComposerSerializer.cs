using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Avatar;

/// <param name="rosterCapacity">
/// Writes the slots nothing can be made in now after the rest, for a client that named
/// <c>avatar_roster_capacity</c>.
/// </param>
internal class AvatarListMessageComposerSerializer(int header, bool rosterCapacity = false)
    : AbstractSerializer<AvatarListMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, AvatarListMessageComposer message)
    {
        packet.WriteInteger(message.Roster.Avatars.Length);

        foreach (var avatar in message.Roster.Avatars)
            AccountAvatarSerializer.Serialize(packet, avatar);

        packet.WriteInteger(message.Roster.CreatableSlots);
        packet.WriteInteger(0); // the client reads an integer here and keeps nothing of it

        if (rosterCapacity)
            packet.WriteInteger(message.Roster.EmptySlots);
    }
}
