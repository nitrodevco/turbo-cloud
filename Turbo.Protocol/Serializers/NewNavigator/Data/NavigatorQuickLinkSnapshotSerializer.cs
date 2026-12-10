using Turbo.Primitives.Navigator.Snapshots;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.NewNavigator.Data;

internal class NavigatorQuickLinkSnapshotSerializer
{
    public static void Serialize(IServerPacket packet, NavigatorQuickLinkSnapshot message)
    {
        packet
            .WriteInteger(message.Id)
            .WriteString(message.SearchCode)
            .WriteString(message.Filter)
            .WriteString(message.Localization);
    }
}
