using Turbo.Primitives.Messages.Incoming.FriendList;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.FriendList;

public class HabboSearchMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new HabboSearchMessage { SearchQuery = packet.PopString() };
}
