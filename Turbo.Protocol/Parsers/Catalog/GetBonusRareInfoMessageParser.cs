using Turbo.Primitives.Messages.Incoming.Catalog;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Catalog;

internal class GetBonusRareInfoMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new GetBonusRareInfoMessage();
}
