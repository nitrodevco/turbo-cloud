using Turbo.Primitives.Messages.Incoming.Inventory.Badges;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Inventory.Badges;

public class GetBadgePointLimitsMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new GetBadgePointLimitsMessage();
}
