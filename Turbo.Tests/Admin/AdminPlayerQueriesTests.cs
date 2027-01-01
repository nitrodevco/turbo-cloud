using System.Globalization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Configuration;
using Turbo.Admin.Players;
using Turbo.Admin.Rooms;
using Turbo.Database.Entities.Catalog;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Moderation;
using Turbo.Database.Entities.Permissions;
using Turbo.Database.Entities.Players;
using Turbo.Database.Entities.Room;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Moderation.Enums;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Grains;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// Staff finding and looking at players: everyone is searchable, who is online comes from the open
/// sessions, and looking at a player never starts anything for a player who is not online.
/// </summary>
public sealed class AdminPlayerQueriesTests : IDisposable
{
    private const int ALICE = 1;
    private const int BOB = 2;
    private const int CAROL = 3;
    private const int MOD = 4;
    private const int CAFE = 10;

    private static readonly DateTime NOW = new(2026, 10, 5, 12, 0, 0, DateTimeKind.Utc);

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(NOW));
    private PlayerId[] _online = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public AdminPlayerQueriesTests()
    {
        _db.Insert(Player(ALICE, "alice", lastLogin: NOW.AddMinutes(-5)));
        _db.Insert(Player(BOB, "bob_100%", lastLogin: NOW.AddDays(-2)));
        _db.Insert(Player(CAROL, "Carol", lastLogin: null));
        _db.Insert(Player(MOD, "moderator", lastLogin: NOW.AddDays(-1)));
        _db.Insert(
            new RoomModelEntity
            {
                Id = 1,
                Name = "model_a",
                Model = "00\r00",
                DoorX = 0,
                DoorY = 0,
                DoorRotation = Rotation.North,
                Enabled = true,
                Custom = false,
            }
        );
        _db.Insert(Room(CAFE, "Alice's Café", ALICE));
        _db.Insert(Room(11, "Alice's Attic", ALICE));
        _db.Insert(
            new CurrencyTypeEntity
            {
                Id = 1,
                Name = "Credits",
                CurrencyType = CurrencyType.Credits,
                Enabled = true,
            }
        );
        _db.Insert(
            new CurrencyTypeEntity
            {
                Id = 2,
                Name = null,
                CurrencyType = CurrencyType.Emeralds,
                Enabled = true,
            }
        );
        _db.Insert(
            new PlayerCurrencyEntity
            {
                Id = 1,
                PlayerEntityId = ALICE,
                CurrencyTypeEntityId = 1,
                Amount = 1500,
            }
        );
        _db.Insert(
            new PlayerCurrencyEntity
            {
                Id = 2,
                PlayerEntityId = ALICE,
                CurrencyTypeEntityId = 2,
                Amount = 30,
            }
        );
        _db.Insert(Sanction(1, "spamming", expiresAt: NOW.AddDays(1), revokedAt: null));
        _db.Insert(Sanction(2, "an old one", expiresAt: NOW.AddDays(-1), revokedAt: null));
        _db.Insert(Sanction(3, "a mistake", expiresAt: null, revokedAt: NOW.AddHours(-1)));

        _fakes.Handlers["GetOnlinePlayerIds"] = _ => (IReadOnlyCollection<PlayerId>)_online;
        _fakes.Handlers["GetActiveRoomAsync"] = _ =>
            Task.FromResult(new RoomPointerSnapshot { RoomId = CAFE, ActiveSinceUtc = NOW });
    }

    public void Dispose()
    {
        _db.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task ANameSearch_IgnoresCase_AndMatchesWildcardsLiterally()
    {
        (await Queries().SearchAsync("CAROL", PlayerSearchMode.Name, false, 1, null, null, Ct))
            .Players.Select(x => x.Name)
            .Should()
            .Equal("Carol");

        (await Queries().SearchAsync("100%", PlayerSearchMode.Name, false, 1, null, null, Ct))
            .Players.Select(x => x.Name)
            .Should()
            .Equal("bob_100%");

        (await Queries().SearchAsync("al_ce", PlayerSearchMode.Name, false, 1, null, null, Ct))
            .Total.Should()
            .Be(0);
    }

    [Fact]
    public async Task SearchResults_CarryEachPlayersFigure()
    {
        var found = await Queries()
            .SearchAsync("", PlayerSearchMode.Name, false, 1, null, null, Ct);

        found.Players.Should().OnlyContain(x => x.Figure == $"hd-180-{x.Id}");
        found.Players.Should().Contain(x => x.Name == "Carol");
    }

    [Fact]
    public async Task AnIdSearch_FindsThatPlayerOnly()
    {
        (await Queries().SearchAsync("2", PlayerSearchMode.Id, false, 1, null, null, Ct))
            .Players.Should()
            .ContainSingle()
            .Which.Name.Should()
            .Be("bob_100%");
        (await Queries().SearchAsync("two", PlayerSearchMode.Id, false, 1, null, null, Ct))
            .Total.Should()
            .Be(0);
    }

    [Fact]
    public async Task Players_ComeMostRecentlyLoggedInFirst_NeverLoggedInLast()
    {
        var result = await Queries()
            .SearchAsync("", PlayerSearchMode.Name, false, 1, null, null, Ct);

        result
            .Players.Select(x => x.Name)
            .Should()
            .Equal("alice", "moderator", "bob_100%", "Carol");
        result.Order.Should().Be(new ListOrder("seen", ListOrder.DESC));
    }

    [Fact]
    public async Task Players_SortByAnyColumnTheListShows_EitherWay()
    {
        // The list no longer shows the rooms a player owns, so it no longer sorts by them: asked
        // for, that order reads as the list's default, most recently seen first.
        var byRooms = await Queries()
            .SearchAsync("", PlayerSearchMode.Name, false, 1, "rooms", null, Ct);

        byRooms.Order.Should().Be(new ListOrder("seen", ListOrder.DESC));
        byRooms
            .Players.Select(x => x.Name)
            .Should()
            .Equal("alice", "moderator", "bob_100%", "Carol");

        // Turned round, who never logged in counts as longest ago.
        (
            await Queries()
                .SearchAsync("", PlayerSearchMode.Name, false, 1, "seen", ListOrder.ASC, Ct)
        )
            .Players.Select(x => x.Name)
            .Should()
            .Equal("Carol", "bob_100%", "moderator", "alice");
    }

    [Fact]
    public async Task OnlineOnly_ShowsWhoHasASessionNow()
    {
        _online = [new PlayerId(BOB)];

        var result = await Queries()
            .SearchAsync("", PlayerSearchMode.Name, true, 1, null, null, Ct);

        result.OnlineNow.Should().Be(1);
        result.Players.Should().ContainSingle().Which.IsOnline.Should().BeTrue();
    }

    [Fact]
    public async Task APlayersPage_ShowsTheirWalletRoomCountAndSanctions()
    {
        var alice = (await Queries().GetAsync(ALICE, Ct))!;

        alice
            .Currencies.Select(x => (x.Name, x.Amount))
            .Should()
            .Equal(("Credits", 1500), ("Emeralds", 30));
        alice.RoomsOwned.Should().Be(2);

        var sanctions = alice.Sanctions.ToDictionary(x => x.Reason);

        sanctions["spamming"].IsActive.Should().BeTrue();
        sanctions["spamming"].IssuerName.Should().Be("moderator");
        sanctions["an old one"].IsActive.Should().BeFalse("it has run out");
        sanctions["a mistake"].IsActive.Should().BeFalse("it was lifted");
        sanctions["a mistake"].RevokedByName.Should().Be("moderator");
    }

    [Fact]
    public async Task APlayersPage_ShowsTheSilenceAndTradeLockThatHoldNow()
    {
        // As :silence and :tradelock leave them: a denial of the node, for a time or for good.
        _db.Insert(Node(1, ALICE, PermissionNodes.Chat.SPEAK, false, NOW.AddHours(1)));
        _db.Insert(Node(2, ALICE, PermissionNodes.TRADE, false, null));
        // Bob's silence has run out, and a grant of trading is not a lock.
        _db.Insert(Node(3, BOB, PermissionNodes.Chat.SPEAK, false, NOW.AddHours(-1)));
        _db.Insert(Node(4, BOB, PermissionNodes.TRADE, true, null));
        // Carol is locked for good, but a temporary grant beats it while it lasts.
        _db.Insert(Node(5, CAROL, PermissionNodes.TRADE, false, null));
        _db.Insert(Node(6, CAROL, PermissionNodes.TRADE, true, NOW.AddDays(1)));

        var alice = (await Queries().GetAsync(ALICE, Ct))!;
        var bob = (await Queries().GetAsync(BOB, Ct))!;
        var carol = (await Queries().GetAsync(CAROL, Ct))!;

        alice.Silenced!.UntilUtc.Should().Be(NOW.AddHours(1));
        alice.TradeLocked.Should().NotBeNull();
        alice.TradeLocked!.UntilUtc.Should().BeNull("it is for good");
        bob.Silenced.Should().BeNull();
        bob.TradeLocked.Should().BeNull();
        carol.TradeLocked.Should().BeNull();
    }

    [Fact]
    public async Task AnOnlinePlayer_ShowsTheRoomTheyAreIn()
    {
        _online = [new PlayerId(ALICE)];

        var alice = (await Queries().GetAsync(ALICE, Ct))!;

        alice.IsOnline.Should().BeTrue();
        alice.CurrentRoom!.Name.Should().Be("Alice's Café");
    }

    [Fact]
    public async Task LookingAtAnOfflinePlayer_StartsNothingForThem()
    {
        var bob = (await Queries().GetAsync(BOB, Ct))!;

        bob.IsOnline.Should().BeFalse();
        bob.CurrentRoom.Should().BeNull();
        _fakes
            .Log.On<IPlayerPresenceGrain>()
            .Should()
            .BeEmpty("calling a presence grain starts it");
    }

    [Fact]
    public async Task Times_ComeBackMarkedAsUtc_SoTheBrowserDoesNotReadThemAsLocal()
    {
        // A last login is optional (never logged in); it used to come back unmarked, and the panel
        // showed a login minutes ago as hours in the future to anyone west of UTC.
        var players = (
            await Queries().SearchAsync("alice", PlayerSearchMode.Name, false, 1, null, null, Ct)
        ).Players;
        var alice = (await Queries().GetAsync(ALICE, Ct))!;

        players[0].LastLoginUtc!.Value.Kind.Should().Be(DateTimeKind.Utc);
        alice.LastLoginUtc!.Value.Kind.Should().Be(DateTimeKind.Utc);
        alice.LastLoginUtc.Should().Be(NOW.AddMinutes(-5));
        alice
            .Sanctions.First(x => x.Reason == "spamming")
            .ExpiresUtc!.Value.Kind.Should()
            .Be(DateTimeKind.Utc);
    }

    /// <summary>The panel offers locking or lifting by it; the page said nothing of the lock.</summary>
    [Fact]
    public async Task APlayer_ShowsWhetherTheirAccountIsSafetyLocked()
    {
        (await Queries().GetAsync(ALICE, Ct))!.SafetyLocked.Should().BeFalse();

        await using (var db = await _db.CreateDbContextAsync(Ct))
            await db
                .Players.Where(x => x.Id == ALICE)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.SafetyLocked, true), Ct);

        var alice = (await Queries().GetAsync(ALICE, Ct))!;

        alice.SafetyLocked.Should().BeTrue();
        alice.IsSystemAccount.Should().BeFalse();
    }

    [Fact]
    public async Task APlayer_ShowsWhetherTheyAreASystemAccount()
    {
        (await Queries().GetAsync(ALICE, Ct))!.IsSystemAccount.Should().BeFalse();

        await using (var db = await _db.CreateDbContextAsync(Ct))
            await db
                .Players.Where(x => x.Id == ALICE)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsSystemAccount, true), Ct);

        (await Queries().GetAsync(ALICE, Ct))!.IsSystemAccount.Should().BeTrue();
    }

    [Fact]
    public async Task AnUnknownPlayer_IsNotFound()
    {
        (await Queries().GetAsync(999, Ct)).Should().BeNull();
        (await Queries().GetInventoryAsync(999, Ct)).Should().BeNull();
    }

    [Fact]
    public async Task APlayersInventory_ListsBadgesWornFirst_AndFurnitureByKindWithWhereItIs()
    {
        _db.Insert(Badge(1, "ZZZ", slot: 0));
        _db.Insert(Badge(2, "ACH_Login1", slot: null));
        _db.Insert(Badge(3, "ADM", slot: 2));
        _db.Insert(Badge(4, "VIP", slot: 1));
        _db.Insert(Definition(1, "chair", ProductType.Floor));
        _db.Insert(Definition(2, "poster", ProductType.Wall));
        _db.Insert(Furni(1, 1, roomId: null));
        _db.Insert(Furni(2, 1, roomId: null));
        _db.Insert(Furni(3, 1, roomId: CAFE));
        _db.Insert(Furni(4, 2, roomId: null));
        // Bob's chair is his, not Alice's.
        _db.Insert(Furni(5, 1, roomId: null, ownerId: BOB));

        var inventory = (await Queries().GetInventoryAsync(ALICE, Ct))!;

        inventory
            .Badges.Select(x => (x.Code, x.Slot))
            .Should()
            .Equal(("VIP", 1), ("ADM", 2), ("ACH_Login1", null), ("ZZZ", null));
        inventory
            .Furniture.Select(x => (x.Name, x.Type, x.InInventory, x.InRooms))
            .Should()
            .Equal(("chair", "floor", 2, 1), ("poster", "wall", 1, 0));
        inventory.FurnitureInInventory.Should().Be(3);
        inventory.FurnitureInRooms.Should().Be(1);
    }

    [Fact]
    public async Task Visits_AreListedNewestFirst_ForThePlayerAndForTheRoom()
    {
        _db.Insert(Visit(1, ALICE, CAFE, NOW.AddHours(-3)));
        _db.Insert(Visit(2, BOB, CAFE, NOW.AddHours(-2)));
        _db.Insert(Visit(3, ALICE, 11, NOW.AddHours(-1)));

        var visits = Visits();

        (
            await visits.SearchAsync(
                ALICE.ToString(CultureInfo.InvariantCulture),
                null,
                1,
                null,
                null,
                Ct
            )
        )
            .Entries.Select(x => (x.RoomName, x.AtUtc))
            .Should()
            .Equal(("Alice's Attic", NOW.AddHours(-1)), ("Alice's Café", NOW.AddHours(-3)));
        (await visits.ForRoomAsync(CAFE, Ct))
            .Select(x => x.PlayerName)
            .Should()
            .Equal("bob_100%", "alice");
    }

    [Fact]
    public async Task TheVisitsLog_IsNarrowedByPlayerNameOrId_AndByRoom()
    {
        _db.Insert(Visit(1, ALICE, CAFE, NOW.AddHours(-3)));
        _db.Insert(Visit(2, BOB, CAFE, NOW.AddHours(-2)));
        _db.Insert(Visit(3, ALICE, 11, NOW.AddHours(-1)));

        var visits = Visits();

        (await visits.SearchAsync(null, null, 1, null, null, Ct))
            .Entries.Select(x => x.Id)
            .Should()
            .Equal(3, 2, 1);
        (await visits.SearchAsync("ALICE", null, 1, null, null, Ct))
            .Entries.Select(x => x.Id)
            .Should()
            .Equal(3, 1);
        (await visits.SearchAsync(null, CAFE, 1, null, null, Ct))
            .Entries.Select(x => x.PlayerName)
            .Should()
            .Equal("bob_100%", "alice");
        (await visits.SearchAsync("alice", CAFE, 1, null, null, Ct))
            .Entries.Select(x => x.Id)
            .Should()
            .Equal(1);
        (await visits.SearchAsync("nobody", null, 1, null, null, Ct)).Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task TheVisitsLog_IsNumberedPages_ByWhenOrByRoom()
    {
        for (var id = 1; id <= 5; id++)
            _db.Insert(Visit(id, ALICE, id % 2 == 0 ? CAFE : 11, NOW.AddMinutes(-10 + id)));

        var visits = Visits(pageSize: 2);
        var second = await visits.SearchAsync(null, null, 2, null, null, Ct);

        second.Entries.Select(x => x.Id).Should().Equal(3, 2);
        (second.Total, second.TotalCapped, second.Page).Should().Be((5, false, 2));
        second.Order.Should().Be(new ListOrder("when", ListOrder.DESC));

        // The café (10) before the attic (11), each newest last as the room's ids come.
        (await Visits().SearchAsync(null, null, 1, "room", null, Ct))
            .Entries.Select(x => x.Id)
            .Should()
            .Equal(2, 4, 1, 3, 5);
        (await Visits().SearchAsync(null, null, 1, "when", ListOrder.ASC, Ct))
            .Entries.Select(x => x.Id)
            .Should()
            .Equal(1, 2, 3, 4, 5);
    }

    [Fact]
    public async Task TheSanctionsLog_ListsEveryPlayersBansAndCautions_NewestFirst_WithWhoGaveThem()
    {
        // Alice's three bans come from the constructor: 1 holds, 2 ran out, 3 was lifted.
        _db.Insert(
            OtherSanction(4, BOB, SanctionKind.Caution, issuer: null, expiresAt: NOW.AddHours(-2))
        );
        _db.Insert(OtherSanction(5, 99, SanctionKind.Ban, issuer: MOD, expiresAt: null));

        var log = await Sanctions().SearchAsync(null, null, null, 1, null, null, Ct);

        log.Total.Should().Be(5);
        log.Entries.Select(x => x.Id).Should().Equal(5, 4, 3, 2, 1);

        var byId = log.Entries.ToDictionary(x => x.Id);

        // A ban on a player who is gone still shows, by their id, and holds while it has no end.
        byId[5].PlayerName.Should().BeNull();
        byId[5].IsActive.Should().BeTrue();
        // A caution from the console: no issuer, and over once given.
        byId[4].PlayerName.Should().Be("bob_100%");
        byId[4].Kind.Should().Be("Caution");
        byId[4].IssuerId.Should().BeNull();
        byId[4].IssuerName.Should().BeNull();
        byId[4].IsActive.Should().BeFalse();
        byId[3].RevokedByName.Should().Be("moderator");
        byId[3].IsActive.Should().BeFalse();
        byId[2].IsActive.Should().BeFalse();
        byId[1].IssuerName.Should().Be("moderator");
        byId[1].IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task TheSanctionsLog_IsNarrowedByPlayer_ByKind_AndByWhetherTheyHoldNow()
    {
        _db.Insert(
            OtherSanction(4, BOB, SanctionKind.Caution, issuer: null, expiresAt: NOW.AddHours(-2))
        );
        _db.Insert(OtherSanction(5, CAROL, SanctionKind.Ban, issuer: MOD, expiresAt: null));

        var sanctions = Sanctions();

        async Task<int[]> IdsAsync(string? player, string? kind, bool? active) =>
            [
                .. (
                    await sanctions.SearchAsync(player, kind, active, 1, null, null, Ct)
                ).Entries.Select(x => x.Id),
            ];

        (await IdsAsync("ALICE", null, null)).Should().Equal(3, 2, 1);
        (await IdsAsync(BOB.ToString(CultureInfo.InvariantCulture), null, null)).Should().Equal(4);
        (await IdsAsync(null, "caution", null)).Should().Equal(4);
        (await IdsAsync(null, "BAN", null)).Should().Equal(5, 3, 2, 1);
        (await IdsAsync(null, null, true)).Should().Equal(5, 1);
        (await IdsAsync(null, null, false)).Should().Equal(4, 3, 2);
        (await IdsAsync("alice", null, true)).Should().Equal(1);
        // A kind the log doesn't know reads as every kind, as a sort it doesn't know reads as its default.
        (await IdsAsync(null, "warning", null)).Should().Equal(5, 4, 3, 2, 1);
        (await IdsAsync("nobody", null, null)).Should().BeEmpty();
    }

    [Fact]
    public async Task TheSanctionsLog_IsNumberedPages_NewestOrOldestFirst()
    {
        _db.Insert(OtherSanction(4, BOB, SanctionKind.Caution, issuer: null, expiresAt: NOW));
        _db.Insert(OtherSanction(5, CAROL, SanctionKind.Ban, issuer: MOD, expiresAt: null));

        var paged = Sanctions(pageSize: 2);
        var second = await paged.SearchAsync(null, null, null, 2, null, null, Ct);

        second.Total.Should().Be(5);
        second.PageSize.Should().Be(2);
        second.Entries.Select(x => x.Id).Should().Equal(3, 2);
        // A page past the last is the last.
        (await paged.SearchAsync(null, null, null, 9, null, null, Ct))
            .Entries.Select(x => x.Id)
            .Should()
            .Equal(1);
        (await Sanctions().SearchAsync(null, null, null, 1, "when", ListOrder.ASC, Ct))
            .Entries.Select(x => x.Id)
            .Should()
            .Equal(1, 2, 3, 4, 5);
    }

    private AdminSanctions Sanctions(int pageSize = 100) =>
        new(_db, Options.Create(new AdminConfig { SanctionsPageSize = pageSize }), _time);

    private static PlayerSanctionEntity OtherSanction(
        int id,
        int playerId,
        SanctionKind kind,
        int? issuer,
        DateTime? expiresAt
    ) =>
        new()
        {
            Id = id,
            PlayerEntityId = playerId,
            Kind = kind,
            Reason = $"reason {id}",
            IssuerEntityId = issuer,
            ExpiresAt = expiresAt,
        };

    private AdminRoomVisits Visits(int pageSize = 100) =>
        new(_db, Options.Create(new AdminConfig { RoomVisitsPageSize = pageSize }));

    private AdminPlayerQueries Queries() =>
        new(
            _db,
            _fakes.Create<IGrainFactory>(),
            _fakes.Create<ISessionGateway>(),
            Options.Create(new AdminConfig()),
            _time
        );

    private static PlayerEntity Player(int id, string name, DateTime? lastLogin) =>
        new()
        {
            Id = id,
            Name = name,
            Figure = $"hd-180-{id}",
            Gender = AvatarGenderType.Male,
            PlayerStatus = PlayerStatusType.Offline,
            LastLoginAt = lastLogin,
        };

    private static PlayerPermissionNodeEntity Node(
        int id,
        int playerId,
        string node,
        bool value,
        DateTime? expiresAt
    ) =>
        new()
        {
            Id = id,
            PlayerEntityId = playerId,
            Node = node,
            Value = value,
            ExpiresAt = expiresAt,
            IsTemporary = expiresAt is not null,
        };

    private static PlayerBadgeEntity Badge(int id, string code, int? slot) =>
        new()
        {
            Id = id,
            PlayerEntityId = ALICE,
            BadgeCode = code,
            SlotId = slot,
            PlayerEntity = null!,
        };

    private static FurnitureDefinitionEntity Definition(int id, string name, ProductType type) =>
        new()
        {
            Id = id,
            SpriteId = id,
            Name = name,
            ProductType = type,
            FurniCategory = FurnitureCategory.Default,
            Logic = "default_floor",
            Width = 1,
            Length = 1,
            StackHeight = 1,
            CanStack = true,
            CanWalk = false,
            CanSit = false,
            CanLay = false,
            CanRecycle = true,
            CanTrade = true,
            CanGroup = true,
            CanSell = true,
        };

    private static FurnitureEntity Furni(
        int id,
        int definitionId,
        int? roomId,
        int ownerId = ALICE
    ) =>
        new()
        {
            Id = id,
            PlayerEntityId = ownerId,
            FurnitureDefinitionEntityId = definitionId,
            RoomEntityId = roomId,
        };

    private static RoomEntryLogEntity Visit(int id, int playerId, int roomId, DateTime at) =>
        new()
        {
            Id = id,
            PlayerEntityId = playerId,
            RoomEntityId = roomId,
            CreatedAt = at,
        };

    private static PlayerSanctionEntity Sanction(
        int id,
        string reason,
        DateTime? expiresAt,
        DateTime? revokedAt
    ) =>
        new()
        {
            Id = id,
            PlayerEntityId = ALICE,
            Kind = SanctionKind.Ban,
            Reason = reason,
            IssuerEntityId = MOD,
            ExpiresAt = expiresAt,
            RevokedAt = revokedAt,
            RevokedByEntityId = revokedAt is null ? null : MOD,
        };

    private static RoomEntity Room(int id, string name, int ownerId) =>
        new()
        {
            Id = id,
            Name = name,
            PlayerEntityId = ownerId,
            RoomModelEntityId = 1,
            DoorMode = RoomDoorModeType.Open,
            UsersNow = 0,
            PlayersMax = 25,
            WallHeight = -1,
            HideWalls = false,
            ThicknessWall = RoomThicknessType.Normal,
            ThicknessFloor = RoomThicknessType.Normal,
            AllowBlocking = true,
            AllowPets = true,
            AllowPetsEat = true,
            TradeType = RoomTradeModeType.Disabled,
            MuteType = ModSettingType.Owner,
            KickType = ModSettingType.Owner,
            BanType = ModSettingType.Owner,
            ChatFloodType = ChatFloodSensitivityType.Minimal,
            LastActive = NOW.AddDays(-id),
            PlayerEntity = null!,
            RoomModelEntity = null!,
        };
}
