using Turbo.Primitives.Messages.Incoming.Avatar;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Revisions.Revision20260909.Parsers.Avatar;

internal class ReleaseReservedNameMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new ReleaseReservedNameMessage { ReservedNameId = packet.PopInt() };
}
