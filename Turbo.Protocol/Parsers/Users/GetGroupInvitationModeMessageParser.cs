using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Users;

internal class GetGroupInvitationModeMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new GetGroupInvitationModeMessage();
}
