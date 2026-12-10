using Turbo.Primitives.Messages.Incoming.FriendList;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.FriendList;

internal class SetRelationshipStatusMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new SetRelationshipStatusMessage
        {
            FriendUserId = packet.PopInt(),
            RelationType = packet.PopInt(),
        };
}
