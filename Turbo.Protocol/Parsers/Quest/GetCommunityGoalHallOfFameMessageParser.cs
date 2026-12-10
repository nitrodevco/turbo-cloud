using Turbo.Primitives.Messages.Incoming.Quest;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Quest;

internal class GetCommunityGoalHallOfFameMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new GetCommunityGoalHallOfFameMessage { GoalCode = packet.PopString() };
}
