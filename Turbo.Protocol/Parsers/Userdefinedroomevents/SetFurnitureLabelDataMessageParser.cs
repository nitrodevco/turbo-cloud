using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Userdefinedroomevents;

internal class SetFurnitureLabelDataMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new SetFurnitureLabelDataMessage { ObjectId = packet.PopInt(), Text = packet.PopString() };
}
