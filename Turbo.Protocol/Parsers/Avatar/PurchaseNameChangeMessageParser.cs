using Turbo.Primitives.Messages.Incoming.Avatar;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Avatar;

internal class PurchaseNameChangeMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new PurchaseNameChangeMessage { Name = packet.PopString() };
}
