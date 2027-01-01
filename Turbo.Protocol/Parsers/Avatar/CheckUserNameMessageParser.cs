using Turbo.Primitives.Messages.Incoming.Avatar;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Avatar;

internal class CheckUserNameMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new CheckUserNameMessage
        {
            Name = packet.PopString(),
            IsPaidChange = packet.Remaining > 0 && packet.PopBoolean(),
        };
}
