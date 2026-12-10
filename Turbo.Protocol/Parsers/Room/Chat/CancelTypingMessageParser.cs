using Turbo.Primitives.Messages.Incoming.Room.Chat;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Room.Chat;

internal class CancelTypingMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new CancelTypingMessage();
}
