using Turbo.Primitives.Messages.Outgoing.Game.Lobby;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Game.Lobby;

internal class AchievementResolutionsMessageComposerSerializer(int header)
    : AbstractSerializer<AchievementResolutionsMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        AchievementResolutionsMessageComposer message
    )
    {
        packet.WriteInteger(message.ObjectId).WriteInteger(message.Achievements.Length);

        foreach (var achievement in message.Achievements)
            packet
                .WriteInteger(achievement.AchievementId)
                .WriteInteger(achievement.Level)
                .WriteString(achievement.BadgeCode)
                .WriteInteger(achievement.RequiredLevel)
                .WriteInteger((int)achievement.State);

        packet.WriteInteger(message.SecondsLeft);
    }
}
