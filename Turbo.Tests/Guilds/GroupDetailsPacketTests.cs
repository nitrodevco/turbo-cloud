using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Orleans;
using Turbo.Database.Entities.Guilds;
using Turbo.Database.Entities.Players;
using Turbo.Database.Entities.Room;
using Turbo.Guilds.Configuration;
using Turbo.Guilds.Grains;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Grains;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Guilds;

/// <summary>
/// The group details packet ends the way Habbo's does: after the 19 fields the client reads
/// (HabboGroupDetailsData.as:63-82) Habbo sends one more int, 50000 for every group (official
/// client capture 2026-10-13: 13 samples, 9 groups, member and not). Turbo stopped at the forum
/// flag, four bytes short.
/// </summary>
public sealed class GroupDetailsPacketTests : IDisposable
{
    private const int GROUP = 10;
    private const int OWNER = 1;
    private const int ALICE = 2;
    private const int BOB = 3;
    private const int CAROL = 4;

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public GroupDetailsPacketTests()
    {
        _fakes.Handlers["GetEditorDataAsync"] = _ =>
            Task.FromResult(
                new GuildEditorDataSnapshot
                {
                    BaseParts = [],
                    SymbolParts = [],
                    BadgeColors = [],
                    PrimaryColors = [],
                    SecondaryColors = [],
                }
            );

        foreach (
            var (id, name) in new[]
            {
                (OWNER, "owner"),
                (ALICE, "alice"),
                (BOB, "bob"),
                (CAROL, "carol"),
            }
        )
            _db.Insert(
                new PlayerEntity
                {
                    Id = id,
                    Name = name,
                    Figure = "hd-180-1",
                    Gender = AvatarGenderType.Male,
                    PlayerStatus = PlayerStatusType.Offline,
                }
            );

        _db.Insert(
            new RoomModelEntity
            {
                Id = 1,
                Name = "model",
                Model = "00\r00",
                DoorX = 0,
                DoorY = 0,
                DoorRotation = Rotation.North,
                Enabled = true,
                Custom = false,
            }
        );
        _db.Insert(
            new RoomEntity
            {
                Id = 9,
                Name = "homeroom",
                PlayerEntityId = OWNER,
                RoomModelEntityId = 1,
                DoorMode = RoomDoorModeType.Open,
                UsersNow = 0,
                PlayersMax = 25,
                WallHeight = -1,
                HideWalls = false,
                ThicknessWall = RoomThicknessType.Normal,
                ThicknessFloor = RoomThicknessType.Normal,
                AllowBlocking = false,
                AllowPets = true,
                AllowPetsEat = true,
                TradeType = RoomTradeModeType.Disabled,
                MuteType = ModSettingType.Owner,
                KickType = ModSettingType.Owner,
                BanType = ModSettingType.Owner,
                ChatFloodType = ChatFloodSensitivityType.Minimal,
                PlayerEntity = null!,
                RoomModelEntity = null!,
            }
        );
        _db.Insert(
            new GuildEntity
            {
                Id = GROUP,
                Name = "Rude name",
                Description = "Rude words",
                BadgeCode = "b05114s19134",
                PrimaryColorId = 1,
                SecondaryColorId = 1,
                GuildType = GuildType.Regular,
                RightsLevel = GuildRightsLevel.Admins,
                PlayerEntityId = OWNER,
                RoomEntityId = 9,
            }
        );

        foreach (
            var (id, player, rank) in new[]
            {
                (1, OWNER, GuildMemberRank.Owner),
                (2, ALICE, GuildMemberRank.Member),
                (3, BOB, GuildMemberRank.Admin),
            }
        )
            _db.Insert(
                new GuildMemberEntity
                {
                    Id = id,
                    GuildEntityId = GROUP,
                    PlayerEntityId = player,
                    Rank = rank,
                    IsFavourite = false,
                }
            );
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Group_details_end_with_the_member_limit()
    {
        var packet = await DetailsAsync(await GroupAsync());

        SkipTheFieldsTheClientReads(packet);

        packet.PopInt().Should().Be(50000);
        packet.Remaining.Should().Be(0);
    }

    [Fact]
    public async Task The_member_limit_is_the_hotels_to_set()
    {
        var packet = await DetailsAsync(
            await GroupAsync(new GuildConfig { DetailsMemberLimit = 1234 })
        );

        SkipTheFieldsTheClientReads(packet);

        packet.PopInt().Should().Be(1234);
    }

    // The editor's member rights checkbox sends 0 ticked and 1 unticked. Turbo read 0 as "the owner
    // only", so the setting did nothing and the client drew no icon beside the group's type.
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task The_editors_checkbox_says_whether_members_can_decorate(
        int sent,
        bool membersCanDecorate
    )
    {
        var group = await GroupAsync();

        (await group.UpdateSettingsAsync(OWNER, GuildType.Regular, (GuildRightsLevel)sent, Ct))
            .Should()
            .BeTrue();

        SkipTheFieldsTheClientReads(await DetailsAsync(group)).Should().Be(membersCanDecorate);
    }

    [Fact]
    public async Task A_group_imported_under_the_old_number_lets_its_members_decorate()
    {
        await using (var db = await _db.CreateDbContextAsync(Ct))
            await db.Guilds.ExecuteUpdateAsync(
                x => x.SetProperty(y => y.RightsLevel, (GuildRightsLevel)2),
                Ct
            );

        await SqlFiles.UpgradeAsync(_db, "2026-12-26: groups whose members may decorate", Ct);

        SkipTheFieldsTheClientReads(await DetailsAsync(await GroupAsync())).Should().BeTrue();
    }

    /// <summary>
    /// The 19 fields of HabboGroupDetailsData, in its order; returns <c>membersCanDecorate</c>.
    /// </summary>
    private static bool SkipTheFieldsTheClientReads(ClientPacket packet)
    {
        packet.PopInt().Should().Be(GROUP);
        packet.PopBoolean();
        packet.PopInt();
        packet.PopString().Should().Be("Rude name");
        packet.PopString();
        packet.PopString();
        packet.PopInt();
        packet.PopString();
        packet.PopInt();
        packet.PopInt();
        packet.PopBoolean();
        packet.PopString();
        packet.PopBoolean();
        packet.PopBoolean();
        packet.PopString().Should().Be("owner");
        packet.PopBoolean();
        var membersCanDecorate = packet.PopBoolean();
        packet.PopInt();
        packet.PopBoolean();

        return membersCanDecorate;
    }

    private static async Task<ClientPacket> DetailsAsync(IGuildGrain group)
    {
        var view = await group.GetViewAsync(ALICE, Ct);

        return PacketHarness.Encode(
            new HabboGroupDetailsMessageComposer
            {
                View = view!,
                RoomName = "homeroom",
                OwnerName = "owner",
                IsFavourite = false,
                OpenDetails = true,
            }
        );
    }

    private async Task<IGuildGrain> GroupAsync(GuildConfig? config = null)
    {
        var grain = GrainHarness.Create<GuildGrain>(_fakes, _db);
        GrainHarness.Replace(grain, new GuildLiveState { GuildId = new GuildId(GROUP) });

        if (config is not null)
            GrainHarness.Replace<GuildConfig>(grain, config);

        await ((Grain)grain).OnActivateAsync(Ct);

        return (IGuildGrain)grain;
    }
}
