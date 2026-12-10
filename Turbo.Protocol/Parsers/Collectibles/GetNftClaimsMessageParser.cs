using Turbo.Primitives.Messages.Incoming.Collectibles;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Collectibles;

internal class GetNftClaimsMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new GetNftClaimsMessage { WalletAddress = packet.PopString() };
}
