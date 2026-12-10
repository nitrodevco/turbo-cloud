using Turbo.Primitives.Messages.Outgoing.NewNavigator;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.NewNavigator.Data;

namespace Turbo.Protocol.Serializers.NewNavigator;

internal class NavigatorMetaDataMessageSerializer(int header)
    : AbstractSerializer<NavigatorMetaDataMessage>(header)
{
    protected override void Serialize(IServerPacket packet, NavigatorMetaDataMessage message)
    {
        packet.WriteInteger(message.TopLevelContexts.Length);

        foreach (var context in message.TopLevelContexts)
        {
            packet.WriteString(context.SearchCode);
            packet.WriteInteger(context.QuickLinks.Length);

            foreach (var quickLink in context.QuickLinks)
            {
                NavigatorQuickLinkSnapshotSerializer.Serialize(packet, quickLink);
            }
        }
    }
}
