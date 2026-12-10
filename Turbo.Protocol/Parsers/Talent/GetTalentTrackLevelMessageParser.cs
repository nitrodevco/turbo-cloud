using Turbo.Primitives.Messages.Incoming.Talent;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Talent;

internal class GetTalentTrackLevelMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new GetTalentTrackLevelMessage();
}
