using Turbo.Primitives.Messages.Incoming.Recycler;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Recycler;

internal class GetRecyclerPrizesMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new GetRecyclerPrizesMessage();
}
