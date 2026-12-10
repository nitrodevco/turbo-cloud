using Turbo.Primitives.Messages.Incoming.Moderator;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Moderator;

internal class ModeratorActionMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new ModeratorActionMessage
        {
            ActionType = packet.PopInt(),
            Message = packet.PopString(),
            Extra = packet.PopString(),
        };
}
