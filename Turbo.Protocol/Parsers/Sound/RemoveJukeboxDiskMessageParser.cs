using Turbo.Primitives.Messages.Incoming.Sound;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Sound;

internal class RemoveJukeboxDiskMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new RemoveJukeboxDiskMessage { Slot = packet.PopInt() };
}
