using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Userdefinedroomevents;

internal class WiredContextMenuSelectMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new WiredContextMenuSelectMessage
        {
            IsUser = packet.PopBoolean(),
            ObjectId = packet.PopInt(),
            OptionId = packet.PopInt(),
        };
}
