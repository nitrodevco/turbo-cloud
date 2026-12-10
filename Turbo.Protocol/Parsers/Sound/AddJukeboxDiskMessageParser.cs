using Turbo.Primitives.Messages.Incoming.Sound;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Sound;

internal class AddJukeboxDiskMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new AddJukeboxDiskMessage { DiskId = packet.PopInt(), Slot = packet.PopInt() };
}
