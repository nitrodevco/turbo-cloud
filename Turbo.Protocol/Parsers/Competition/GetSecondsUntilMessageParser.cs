using Turbo.Primitives.Messages.Incoming.Competition;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Competition;

internal class GetSecondsUntilMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new GetSecondsUntilMessage { TimeStr = packet.PopString() };
}
