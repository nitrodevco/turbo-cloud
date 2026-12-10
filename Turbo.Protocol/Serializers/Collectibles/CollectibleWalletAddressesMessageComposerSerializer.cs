using Turbo.Primitives.Messages.Outgoing.Collectibles;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Collectibles;

internal class CollectibleWalletAddressesMessageComposerSerializer(int header)
    : AbstractSerializer<CollectibleWalletAddressesMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        CollectibleWalletAddressesMessageComposer message
    )
    {
        packet
            .WriteString(message.StardustWalletAddress)
            .WriteInteger(message.WalletAddresses.Length);

        foreach (var address in message.WalletAddresses)
            packet.WriteString(address);
    }
}
