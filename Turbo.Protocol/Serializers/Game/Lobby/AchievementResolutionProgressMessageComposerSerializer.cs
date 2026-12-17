using Turbo.Primitives.Messages.Outgoing.Game.Lobby;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Game.Lobby;

internal class AchievementResolutionProgressMessageComposerSerializer(int header)
    : AbstractSerializer<AchievementResolutionProgressMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        AchievementResolutionProgressMessageComposer message
    ) =>
        packet
            .WriteInteger(message.ObjectId)
            .WriteInteger(message.AchievementId)
            .WriteString(message.BadgeCode)
            .WriteInteger(message.Progress)
            .WriteInteger(message.Total)
            .WriteInteger(message.SecondsLeft);
}
