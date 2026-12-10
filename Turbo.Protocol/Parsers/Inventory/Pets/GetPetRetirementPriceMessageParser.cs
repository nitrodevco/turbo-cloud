using Turbo.Primitives.Messages.Incoming.Inventory.Pets;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Inventory.Pets;

internal class GetPetRetirementPriceMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new GetPetRetirementPriceMessage();
}
