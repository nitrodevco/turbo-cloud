using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Userdefinedroomevents;

internal class WiredOpenContractMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet)
    {
        var contractId = packet.PopInt();

        return new WiredOpenContractMessage { ContractId = contractId };
    }
}
