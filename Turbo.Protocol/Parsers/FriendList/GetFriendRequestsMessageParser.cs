using Turbo.Primitives.Messages.Incoming.FriendList;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.FriendList;

public class GetFriendRequestsMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new GetFriendRequestsMessage();
}
