using Turbo.Primitives.Messages.Incoming.Nft;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Nft;

internal class SaveUserNftWardrobeMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new SaveUserNftWardrobeMessage { OutfitId = packet.PopString() };
}
