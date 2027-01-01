using Turbo.Primitives.Packets;
using Turbo.Primitives.Players.Snapshots;

namespace Turbo.Protocol.Serializers.Avatar;

/// <summary>An avatar as the avatar switcher reads it: id, name, figure, all strings.</summary>
internal static class AccountAvatarSerializer
{
    public static void Serialize(IServerPacket packet, AccountAvatarSnapshot avatar)
    {
        packet.WriteString(avatar.Id.ToString());
        packet.WriteString(avatar.Name);
        packet.WriteString(avatar.Figure);
    }
}
