using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Catalog.Data;

internal class CatalogPageSnapshotSerializer
{
    public static void Serialize(IServerPacket packet, CatalogPageSnapshot message)
    {
        packet
            .WriteBoolean(message.Visible)
            .WriteInteger(message.Icon)
            .WriteInteger(message.Id)
            .WriteString(message.Name ?? string.Empty)
            .WriteString(message.Localization ?? string.Empty);
    }
}
