using Turbo.Primitives.Messages.Incoming.Landingview.Votes;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Landingview.Votes;

internal class CommunityGoalVoteMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new CommunityGoalVoteMessage { VoteOption = packet.PopInt() };
}
