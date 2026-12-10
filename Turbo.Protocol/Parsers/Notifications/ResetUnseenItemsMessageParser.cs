using Turbo.Primitives.Messages.Incoming.Notifications;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Notifications;

internal class ResetUnseenItemsMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new ResetUnseenItemsMessage { Category = packet.PopInt() };
}
