using Turbo.Primitives.Messages.Incoming.Sound;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Sound;

internal class GetSongInfoMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new GetSongInfoMessage { SongIds = packet.PopList(bytesPerItem: 4, p => p.PopInt()) };
}
