using Turbo.Primitives.Messages.Incoming.Navigator;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Navigator;

internal class EditEventMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new EditEventMessage
        {
            Id = packet.PopInt(),
            Name = packet.PopString(),
            Description = packet.PopString(),
        };
}
