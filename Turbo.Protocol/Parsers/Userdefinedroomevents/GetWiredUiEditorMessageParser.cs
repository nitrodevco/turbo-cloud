using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Userdefinedroomevents;

internal class GetWiredUiEditorMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new GetWiredUiEditorMessage { FurniId = packet.PopInt() };
}
