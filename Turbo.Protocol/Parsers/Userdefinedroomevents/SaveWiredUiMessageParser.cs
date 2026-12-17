using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Parsers.Userdefinedroomevents.Data;

namespace Turbo.Protocol.Parsers.Userdefinedroomevents;

internal class SaveWiredUiMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new SaveWiredUiMessage { Ui = WiredUiParser.Parse(packet) };
}
