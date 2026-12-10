using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Userdefinedroomevents;

internal class WiredTradeConfirmMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet)
    {
        var isFinalConfirm = packet.PopBoolean();

        return new WiredTradeConfirmMessage { IsFinalConfirm = isFinalConfirm };
    }
}
