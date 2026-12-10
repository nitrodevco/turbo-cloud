using System;
using Turbo.Primitives.Navigator.Snapshots;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Navigator.Data;

namespace Turbo.Protocol.Serializers.NewNavigator.Data;

internal class NavigatorSearchResultBlockSerializer
{
    public static void Serialize(
        IServerPacket packet,
        NavigatorSearchResultBlockSnapshot message,
        DateTime nowUtc
    )
    {
        packet
            .WriteString(message.SearchCode)
            .WriteString(message.Text)
            .WriteInteger((int)message.ActionAllowed)
            .WriteBoolean(message.ForceClosed)
            .WriteInteger((int)message.ViewMode)
            .WriteInteger(message.Results.Length);

        foreach (var result in message.Results)
        {
            RoomSettingsSerializer.Serialize(packet, result, nowUtc);
        }
    }
}
