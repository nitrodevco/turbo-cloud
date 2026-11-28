using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Revisions.Revision20260909.Serializers.Room.Engine.Data;

namespace Turbo.Revisions.Revision20260909.Serializers.Room.Engine;

internal class UserChangeMessageComposerSerializer(int header)
    : AbstractSerializer<UserChangeMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, UserChangeMessageComposer message)
    {
        packet
            .WriteInteger(message.ObjectId)
            .WriteString(message.Figure)
            // Lower case, unlike FigureUpdate's (official client captures: UserChange 18 of 18
            // "m" or "f"; FigureUpdate "M").
            .WriteString(message.Gender.ToLegacyString().ToLowerInvariant())
            .WriteString(message.CustomInfo)
            .WriteInteger(message.AchievementScore);

        // The same block for every client: build 116 did not change this packet's layout.
        AvatarCollectiblesSerializer.Serialize(packet, message.Collectibles);

        packet.WriteInteger(message.BadgesRank);
    }
}
