using Turbo.Primitives.Packets;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots.Avatars;

namespace Turbo.Protocol.Serializers.Room.Engine.Data;

internal class RoomAvatarSerializer
{
    /// <summary>
    /// One user of the Users packet. <paramref name="avatarCollectibles"/> is the layout a client
    /// with <c>avatar_collectibles</c> reads, which differs for a real user only.
    /// </summary>
    public static void Serialize(
        IServerPacket packet,
        RoomAvatarSnapshot item,
        bool avatarCollectibles = false
    )
    {
        packet
            .WriteInteger(item.WebId)
            .WriteString(item.Name)
            .WriteString(item.Motto)
            .WriteString(item.Figure)
            .WriteInteger(item.ObjectId)
            .WriteInteger(item.X)
            .WriteInteger(item.Y)
            .WriteString(item.Z.ToString())
            .WriteInteger((int)item.BodyRotation)
            .WriteInteger((int)item.AvatarType);

        switch (item)
        {
            case RoomPlayerAvatarSnapshot player:
                SerializePlayerAvatar(packet, player, avatarCollectibles);
                break;
            case RoomPetAvatarSnapshot pet:
                SerializePetAvatar(packet, pet);
                break;
            case RoomRentableBotAvatarSnapshot bot:
                SerializeRentableBotAvatar(packet, bot);
                break;
        }
    }

    /// <summary>
    /// A real user. With <paramref name="avatarCollectibles"/> build 116's
    /// <c>UsersMessageParser</c> reads, after the moderator flag, a string it keeps nothing of,
    /// the collectibles, the badges rank and an integer: what the user is to the group whose
    /// homeroom the room is, which build 140 is the first to keep. What the string stands for is
    /// not known, so it goes out empty.
    /// </summary>
    public static void SerializePlayerAvatar(
        IServerPacket packet,
        RoomPlayerAvatarSnapshot snapshot,
        bool avatarCollectibles = false
    )
    {
        packet
            .WriteString(AvatarGenderTypeExtensions.ToLegacyString(snapshot.Gender))
            .WriteInteger(snapshot.GroupId)
            .WriteInteger((int)snapshot.GroupStatus)
            .WriteString(snapshot.GroupName)
            .WriteString(snapshot.SwimFigure)
            .WriteInteger(snapshot.ActivityPoints)
            .WriteBoolean(snapshot.IsModerator);

        if (!avatarCollectibles)
        {
            packet.WriteInteger(snapshot.BadgesRank);

            return;
        }

        packet.WriteString(string.Empty);
        AvatarCollectiblesSerializer.Serialize(packet, snapshot.Collectibles);
        packet.WriteInteger(snapshot.BadgesRank).WriteInteger((int)snapshot.HomeroomStanding);
    }

    public static void SerializePetAvatar(IServerPacket packet, RoomPetAvatarSnapshot snapshot)
    {
        packet
            .WriteInteger(snapshot.SubType)
            .WriteInteger(snapshot.OwnerId)
            .WriteString(snapshot.OwnerName)
            .WriteInteger(snapshot.RarityLevel)
            .WriteBoolean(snapshot.HasSaddle)
            .WriteBoolean(snapshot.IsRiding)
            .WriteBoolean(snapshot.CanBreed)
            .WriteBoolean(snapshot.CanHarvest)
            .WriteBoolean(snapshot.CanRevive)
            .WriteBoolean(snapshot.HasBreedingPermission)
            .WriteInteger(snapshot.PetLevel)
            .WriteString(snapshot.PetPosture);
    }

    public static void SerializeRentableBotAvatar(
        IServerPacket packet,
        RoomRentableBotAvatarSnapshot snapshot
    )
    {
        packet
            .WriteString(AvatarGenderTypeExtensions.ToLegacyString(snapshot.Gender))
            .WriteInteger(snapshot.OwnerId)
            .WriteString(snapshot.OwnerName)
            .WriteInteger(snapshot.BotSkills.Length);

        foreach (var skill in snapshot.BotSkills)
            packet.WriteShort(skill);
    }
}
