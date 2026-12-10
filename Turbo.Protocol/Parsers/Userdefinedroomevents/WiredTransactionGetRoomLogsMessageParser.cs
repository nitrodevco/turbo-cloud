using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Userdefinedroomevents;

internal class WiredTransactionGetRoomLogsMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet)
    {
        var pageSize = packet.PopInt();
        var page = packet.PopInt();

        return new WiredTransactionGetRoomLogsMessage { PageSize = pageSize, Page = page };
    }
}
