using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Userdefinedroomevents;

internal class WiredClickUserMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new WiredClickUserMessage { ObjectId = packet.PopInt() };
}
