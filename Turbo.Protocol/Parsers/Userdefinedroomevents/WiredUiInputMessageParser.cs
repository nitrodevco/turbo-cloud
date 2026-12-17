using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Userdefinedroomevents;

internal class WiredUiInputMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new WiredUiInputMessage
        {
            FurniId = packet.PopInt(),
            RequestId = packet.PopInt(),
            Input = packet.PopString(),
            Value = packet.PopString(),
        };
}
