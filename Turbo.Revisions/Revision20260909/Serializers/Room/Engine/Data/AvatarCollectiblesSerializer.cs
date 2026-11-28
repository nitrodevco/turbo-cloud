using Turbo.Primitives.Packets;
using Turbo.Primitives.Rooms.Snapshots.Avatars;

namespace Turbo.Revisions.Revision20260909.Serializers.Room.Engine.Data;

/// <summary>
/// The collectibles a user wears, as the client reads them in the Users and UserChange packets:
/// the NFT avatar's id, a count, then per piece its figure set, serial number and series size.
/// </summary>
internal static class AvatarCollectiblesSerializer
{
    public static void Serialize(IServerPacket packet, AvatarCollectiblesSnapshot collectibles)
    {
        packet.WriteString(collectibles.NftAvatarId).WriteInteger(collectibles.Items.Length);

        foreach (var item in collectibles.Items)
            packet
                .WriteInteger(item.FigureSetId)
                .WriteInteger(item.SerialNumber)
                .WriteInteger(item.SeriesSize);
    }
}
