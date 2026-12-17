using FluentAssertions;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Networking.Features;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots.Avatars;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Protocol;

/// <summary>
/// Client build 116 reads what a user wears that is a collectible: in the Users packet only when
/// it named <c>avatar_collectibles</c>, where a real user then also carries a string the client
/// keeps nothing of and an integer, and in UserChange always. The same build reads one more
/// integer in each entry of UserUpdate. Build 140 is the first to keep the two integers: what the
/// user is to the group whose homeroom the room is. Any other client is written exactly what it
/// was before.
/// </summary>
public sealed class AvatarCollectiblesPacketTests
{
    private const int PLAYER = 7;
    private const int OBJECT = 3;
    private const int SCORE = 420;
    private const int BADGES_RANK = 5;

    private static readonly AvatarCollectiblesSnapshot Worn = new()
    {
        NftAvatarId = "1234",
        Items =
        [
            new AvatarCollectibleSnapshot
            {
                FigureSetId = 5001,
                SerialNumber = 12,
                SeriesSize = 300,
            },
            new AvatarCollectibleSnapshot
            {
                FigureSetId = 5002,
                SerialNumber = 7,
                SeriesSize = 0,
            },
        ],
    };

    [Fact]
    public void An_older_client_reads_a_user_that_ends_at_the_badges_rank_whatever_they_wear()
    {
        var plain = Write(Plain<UsersMessageComposer>(), Users(Player(Worn)));

        plain
            .ToArray()
            .Should()
            .Equal(
                Write(Plain<UsersMessageComposer>(), Users(Player())).ToArray(),
                "its layout has no place for collectibles"
            );

        var packet = Read(plain);

        packet.PopInt().Should().Be(1);
        ReadUserUpToTheModeratorFlag(packet);
        packet.PopInt().Should().Be(BADGES_RANK);
        packet.End.Should().BeTrue();
    }

    [Fact]
    public void A_client_with_the_feature_reads_a_user_with_what_they_wear()
    {
        var packet = Read(Write(Feature<UsersMessageComposer>(), Users(Player(Worn))));

        packet.PopInt().Should().Be(1);
        ReadUserUpToTheModeratorFlag(packet);
        packet.PopString().Should().BeEmpty("the client keeps nothing of this string");
        packet.PopString().Should().Be("1234");
        packet.PopInt().Should().Be(2);
        (packet.PopInt(), packet.PopInt(), packet.PopInt()).Should().Be((5001, 12, 300));
        (packet.PopInt(), packet.PopInt(), packet.PopInt()).Should().Be((5002, 7, 0));
        packet.PopInt().Should().Be(BADGES_RANK);
        packet.PopInt().Should().Be((int)RoomGuildStandingType.Member);
        packet.End.Should().BeTrue();
    }

    [Fact]
    public void A_client_with_the_feature_reads_a_user_who_wears_no_collectible()
    {
        var packet = Read(Write(Feature<UsersMessageComposer>(), Users(Player())));

        packet.PopInt().Should().Be(1);
        ReadUserUpToTheModeratorFlag(packet);
        packet.PopString().Should().BeEmpty();
        packet.PopString().Should().BeEmpty("no NFT avatar");
        packet.PopInt().Should().Be(0, "no numbered clothing");
        packet.PopInt().Should().Be(BADGES_RANK);
        packet.PopInt().Should().Be((int)RoomGuildStandingType.Member);
        packet.End.Should().BeTrue();
    }

    [Fact]
    public void A_pet_is_written_the_same_for_both_clients()
    {
        var users = Users(Pet());

        Write(Feature<UsersMessageComposer>(), users)
            .ToArray()
            .Should()
            .Equal(Write(Plain<UsersMessageComposer>(), users).ToArray());
    }

    [Fact]
    public void An_older_clients_user_update_ends_each_entry_at_its_status()
    {
        var packet = Read(Write(Plain<UserUpdateMessageComposer>(), Update(Player(), Pet())));

        packet.PopInt().Should().Be(2);
        ReadUpdateUpToTheStatus(packet).Should().Be(OBJECT);
        ReadUpdateUpToTheStatus(packet).Should().Be(OBJECT + 1);
        packet.End.Should().BeTrue();
    }

    [Fact]
    public void A_client_with_the_feature_reads_one_more_integer_after_each_status()
    {
        var packet = Read(Write(Feature<UserUpdateMessageComposer>(), Update(Player(), Pet())));

        packet.PopInt().Should().Be(2);
        ReadUpdateUpToTheStatus(packet).Should().Be(OBJECT);
        packet.PopInt().Should().Be((int)RoomGuildStandingType.Member);
        ReadUpdateUpToTheStatus(packet).Should().Be(OBJECT + 1);
        packet.PopInt().Should().Be(0);
        packet.End.Should().BeTrue();
    }

    [Fact]
    public void A_user_change_carries_what_the_user_wears_for_every_client()
    {
        PacketHarness
            .Protocol.FeatureSerializers[ClientFeatures.AVATAR_COLLECTIBLES]
            .Should()
            .NotContainKey(typeof(UserChangeMessageComposer), "its layout is the same for all");

        var packet = PacketHarness.Encode(Change(Worn));

        ReadChangeUpToTheScore(packet);
        packet.PopString().Should().Be("1234");
        packet.PopInt().Should().Be(2);
        (packet.PopInt(), packet.PopInt(), packet.PopInt()).Should().Be((5001, 12, 300));
        (packet.PopInt(), packet.PopInt(), packet.PopInt()).Should().Be((5002, 7, 0));
        packet.PopInt().Should().Be(BADGES_RANK);
        packet.End.Should().BeTrue();
    }

    [Fact]
    public void A_user_change_of_a_user_who_wears_no_collectible_has_an_empty_block()
    {
        var packet = PacketHarness.Encode(Change(AvatarCollectiblesSnapshot.NONE));

        ReadChangeUpToTheScore(packet);
        packet.PopString().Should().BeEmpty();
        packet.PopInt().Should().Be(0);
        packet.PopInt().Should().Be(BADGES_RANK);
        packet.End.Should().BeTrue();
    }

    [Fact]
    public void The_feature_replaces_only_the_two_packets_whose_layout_differs()
    {
        var replaced = PacketHarness.Protocol.FeatureSerializers[
            ClientFeatures.AVATAR_COLLECTIBLES
        ];

        replaced
            .Keys.Should()
            .BeEquivalentTo([typeof(UsersMessageComposer), typeof(UserUpdateMessageComposer)]);

        foreach (var (type, serializer) in replaced)
            serializer.Header.Should().Be(PacketHarness.Protocol.Serializers[type].Header);
    }

    private static void ReadUserUpToTheModeratorFlag(ClientPacket packet)
    {
        packet.PopInt().Should().Be(PLAYER);
        packet.PopString().Should().Be("name");
        packet.PopString().Should().Be("motto");
        packet.PopString().Should().Be("hd-180-1");
        packet.PopInt().Should().Be(OBJECT);
        packet.PopInt().Should().Be(4);
        packet.PopInt().Should().Be(6);
        packet.PopString();
        packet.PopInt().Should().Be((int)Rotation.South);
        packet.PopInt().Should().Be((int)RoomObjectType.Player);
        packet.PopString().Should().Be("M");
        packet.PopInt().Should().Be(-1);
        packet.PopInt().Should().Be((int)WornGuildStatus.None);
        packet.PopString().Should().BeEmpty();
        packet.PopString().Should().BeEmpty();
        packet.PopInt().Should().Be(SCORE);
        packet.PopBoolean().Should().BeTrue();
    }

    private static int ReadUpdateUpToTheStatus(ClientPacket packet)
    {
        var objectId = packet.PopInt();

        packet.PopInt().Should().Be(4);
        packet.PopInt().Should().Be(6);
        packet.PopString();
        packet.PopInt().Should().Be((int)Rotation.North);
        packet.PopInt().Should().Be((int)Rotation.South);
        packet.PopInt().Should().Be(0);
        packet.PopString().Should().Be("/flatctrl 4/");

        return objectId;
    }

    private static void ReadChangeUpToTheScore(ClientPacket packet)
    {
        packet.PopInt().Should().Be(OBJECT);
        packet.PopString().Should().Be("hd-180-1");
        packet.PopString().Should().Be("m");
        packet.PopString().Should().Be("motto");
        packet.PopInt().Should().Be(SCORE);
    }

    private static UsersMessageComposer Users(params RoomAvatarSnapshot[] avatars) =>
        new() { Avatars = [.. avatars] };

    private static UserUpdateMessageComposer Update(params RoomAvatarSnapshot[] avatars) =>
        new() { Avatars = [.. avatars] };

    private static UserChangeMessageComposer Change(AvatarCollectiblesSnapshot collectibles) =>
        new()
        {
            ObjectId = OBJECT,
            Figure = "hd-180-1",
            Gender = AvatarGenderType.Male,
            CustomInfo = "motto",
            AchievementScore = SCORE,
            BadgesRank = BADGES_RANK,
            Collectibles = collectibles,
        };

    private static RoomPlayerAvatarSnapshot Player(
        AvatarCollectiblesSnapshot? collectibles = null
    ) =>
        new()
        {
            AvatarType = RoomObjectType.Player,
            WebId = PLAYER,
            Name = "name",
            Motto = "motto",
            Figure = "hd-180-1",
            ObjectId = OBJECT,
            X = 4,
            Y = 6,
            Z = Altitude.Zero,
            BodyRotation = Rotation.South,
            HeadRotation = Rotation.North,
            JumpPower = 0,
            Status = "/flatctrl 4/",
            DanceType = AvatarDanceType.None,
            EffectId = 0,
            IsIdle = false,
            Gender = AvatarGenderType.Male,
            GroupId = -1,
            GroupStatus = WornGuildStatus.None,
            GroupName = string.Empty,
            SwimFigure = string.Empty,
            ActivityPoints = SCORE,
            IsModerator = true,
            BadgesRank = BADGES_RANK,
            Collectibles = collectibles ?? AvatarCollectiblesSnapshot.NONE,
            HomeroomStanding = RoomGuildStandingType.Member,
        };

    private static RoomPetAvatarSnapshot Pet() =>
        new()
        {
            AvatarType = RoomObjectType.Pet,
            WebId = 55,
            Name = "Luna",
            Motto = string.Empty,
            Figure = "0 1 FFFFFF",
            ObjectId = OBJECT + 1,
            X = 4,
            Y = 6,
            Z = Altitude.Zero,
            BodyRotation = Rotation.South,
            HeadRotation = Rotation.North,
            JumpPower = 0,
            Status = "/flatctrl 4/",
            DanceType = AvatarDanceType.None,
            EffectId = 0,
            IsIdle = false,
            SubType = 0,
            OwnerId = PLAYER,
            OwnerName = "name",
            RarityLevel = 0,
            HasSaddle = false,
            IsRiding = false,
            CanBreed = false,
            CanHarvest = false,
            CanRevive = false,
            HasBreedingPermission = false,
            PetLevel = 1,
            PetPosture = string.Empty,
        };

    private static ISerializer Plain<T>() => PacketHarness.Protocol.Serializers[typeof(T)];

    private static ISerializer Feature<T>() =>
        PacketHarness.Protocol.FeatureSerializers[ClientFeatures.AVATAR_COLLECTIBLES][typeof(T)];

    /// <summary>The payload a serializer writes, without its frame (length and header).</summary>
    private static ReadOnlyMemory<byte> Write(ISerializer serializer, IComposer composer)
    {
        using var written = serializer.Serialize(composer);

        return written.ToArray().AsMemory(6);
    }

    private static ClientPacket Read(ReadOnlyMemory<byte> payload) => new(0, payload);
}
