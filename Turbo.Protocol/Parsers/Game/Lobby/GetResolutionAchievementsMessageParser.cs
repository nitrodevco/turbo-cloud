using Turbo.Primitives.Messages.Incoming.Game.Lobby;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Game.Lobby;

internal class GetResolutionAchievementsMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new GetResolutionAchievementsMessage
        {
            ObjectId = packet.PopInt(),
            AchievementId = packet.PopInt(),
        };
}
