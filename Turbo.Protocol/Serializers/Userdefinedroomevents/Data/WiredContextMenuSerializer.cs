using System.Collections.Immutable;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents.Data;

/// <summary>The "Context Menu Item" buttons of a menu: a count, then int id, string name, bool enabled.</summary>
internal static class WiredContextMenuSerializer
{
    public static void Serialize(
        IServerPacket packet,
        ImmutableArray<WiredContextMenuOptionSnapshot> options
    )
    {
        packet.WriteInteger(options.Length);

        foreach (var option in options)
            packet
                .WriteInteger(option.OptionId)
                .WriteString(option.Name)
                .WriteBoolean(option.Enabled);
    }
}
