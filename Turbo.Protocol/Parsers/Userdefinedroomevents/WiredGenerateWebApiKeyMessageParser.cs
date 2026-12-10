using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Userdefinedroomevents;

internal class WiredGenerateWebApiKeyMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new WiredGenerateWebApiKeyMessage
        {
            WiredId = packet.PopInt(),
            IsReadKey = packet.PopBoolean(),
        };
}
