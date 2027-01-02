using System.Collections.Immutable;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Catalog;
using Turbo.Catalog;
using Turbo.Catalog.Configuration;
using Turbo.Catalog.Providers;
using Turbo.Database.Entities.Catalog;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Grains;
using Turbo.Primitives.Catalog.Providers;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Messages.Incoming.Recycler;
using Turbo.Primitives.Messages.Outgoing.Recycler;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Catalog;

/// <summary>
/// The recycler as nitro-next's port of Flash's <c>catalog/recycler/RecyclerLogic</c> drives it:
/// <c>GetRecyclerStatus</c> when the page opens (<c>init</c>), <c>GetRecyclerPrizes</c> for the
/// prizes page (<c>getPrizeTable</c>) and <c>RecycleItems</c> with the strip id in each slot
/// (<c>executeRecycler</c>). The client reads status 2 as closed and 3 as cooling down
/// (<c>setSystemStatus</c>), and a finished status of 2 as "the recycler is closed"
/// (<c>setFinished</c>). The prize table is the hotel's rows, entered as staff enter them and
/// read by the grain through the provider the server keeps them in.
/// </summary>
public sealed class RecyclerTests : IDisposable
{
    private const string STAFF = "panel:tester";

    private const int PLAYER = 1;
    private const int SLOTS = 3;
    private const int COST = 10;
    private const int COMMON = 5000;
    private const int RARE = 5001;
    private const int BOX = 5002;

    private readonly Fakes _fakes = new();
    private readonly SqliteDb _db = new();
    private readonly ManualTimeProvider _time = new();
    private readonly RecyclerPrizeProvider _prizes;
    private readonly AdminRecyclerEditor _editor;
    private bool _entered;

    /// <summary>The player's inventory: item id to (recyclable, rented).</summary>
    private readonly Dictionary<int, (bool Recyclable, bool Rented)> _held = [];
    private readonly List<int> _granted = [];

    /// <summary>The boxes made: the box's definition, the prize's, and the date it was wrapped.</summary>
    private readonly List<(int Box, int Prize, DateTime WrappedAt)> _boxed = [];
    private readonly Queue<int> _rolls = [];
    private int _duckets = 100;
    private int _charged;
    private int _nextItemId = 900;
    private bool _prizeFails;

    private readonly TestOptionsMonitor<CatalogConfig> _options = new(new());

    private RecyclerConfig _config = new() { NumberOfSlots = SLOTS, DucketCost = COST };

    /// <summary>The prize table staff entered: each level with its odds and its furni.</summary>
    private (int Level, int Odds, string[] Furni)[] _table =
    [
        (2, 40, ["eco_table1", "not_in_this_hotel"]),
        (1, 1, ["eco_fruits1"]),
        (3, 200, ["not_in_this_hotel"]),
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public RecyclerTests()
    {
        var definitions = _fakes.Create<IFurnitureDefinitionProvider>();

        _prizes = new RecyclerPrizeProvider(
            _db,
            definitions,
            NullLogger<IRecyclerPrizeProvider>.Instance
        );
        _editor = new AdminRecyclerEditor(
            _db,
            _prizes,
            definitions,
            NullLogger<AdminRecyclerEditor>.Instance
        );

        for (var id = 1; id <= SLOTS; id++)
            _held[id] = (true, false);

        _fakes.Handlers["TryGetDefinitionByName"] = call =>
            (string)call.Args[0]! switch
            {
                "eco_fruits1" => Definition(COMMON, "eco_fruits1"),
                "eco_table1" => Definition(RARE, "eco_table1"),
                _ => null,
            };
        _fakes.Handlers["GetItemSnapshotsAsync"] = call =>
            Task.FromResult(
                ((ImmutableArray<RoomObjectId>)call.Args[0]!)
                    .Where(x => _held.ContainsKey(x.Value))
                    .Select(x => Item(x.Value))
                    .ToImmutableArray()
            );
        // The furni used up and the prize made, all or none.
        _fakes.Handlers["RecycleFurnitureAsync"] = call =>
        {
            var ids = ((ImmutableArray<RoomObjectId>)call.Args[0]!).Select(x => x.Value).ToList();

            if (_prizeFails)
                throw new InvalidOperationException("the inventory is down");

            if (!ids.All(_held.ContainsKey))
                return Task.FromResult<FurnitureItemSnapshot?>(null);

            ids.ForEach(id => _held.Remove(id));

            var id = _nextItemId++;
            var prize = (int)call.Args[1]!;
            var box = (int?)call.Args[2];

            _held[id] = (box is null, false);

            if (box is { } boxId)
                _boxed.Add((boxId, prize, (DateTime)call.Args[3]!));
            else
                _granted.Add(prize);

            return Task.FromResult<FurnitureItemSnapshot?>(Item(id, box ?? prize));
        };
        _fakes.Handlers["ChargeAsync"] = call =>
        {
            var amount = ((List<WalletDebitRequest>)call.Args[0]!).Sum(x => x.Amount);

            if (_duckets < amount)
                return Task.FromResult(
                    WalletDebitResult.InsufficientBalance(
                        new WalletDebitFailure
                        {
                            CurrencyKind = CurrencyKind.ActivityPoints(0),
                            Amount = amount,
                        }
                    )
                );

            _duckets -= amount;
            _charged = amount;

            return Task.FromResult(WalletDebitResult.Success() with { ChargeOpened = true });
        };
        _fakes.Handlers["RefundChargeAsync"] = _ =>
        {
            _duckets += _charged;

            return Task.FromResult(ChargeRefundResult.Refunded);
        };
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public void RecycleItems_reads_the_count_then_the_strip_id_of_each_slot()
    {
        var message = (RecycleItemsMessage)
            PacketHarness.Parse(
                PacketHarness.Incoming("RecycleItemsMessageEvent"),
                PacketHarness.Payload(w => w.Int(3).Int(11).Int(12).Int(13))
            );

        message.ItemIds.Select(x => x.Value).Should().Equal(11, 12, 13);
    }

    [Fact]
    public void The_answers_are_written_as_the_client_reads_them()
    {
        var status = PacketHarness.Encode(
            new RecyclerStatusMessageComposer
            {
                Status = new() { Status = RecyclerStatusType.Timeout, TimeoutSeconds = 42 },
            }
        );

        status.Header.Should().Be(PacketHarness.Outgoing("RecyclerStatusMessageComposer"));
        (status.PopInt(), status.PopInt(), status.Remaining).Should().Be((3, 42, 0));

        var finished = PacketHarness.Encode(
            new RecyclerFinishedMessageComposer
            {
                Result = new() { Status = RecyclerFinishedType.Recycled, PrizeId = 900 },
            }
        );

        (finished.PopInt(), finished.PopInt(), finished.Remaining).Should().Be((1, 900, 0));

        // PrizeLevelMessageData: id, odds, prizes; PrizeMessageData: code, count 1, type, sprite.
        var prizes = PacketHarness.Encode(
            new RecyclerPrizesMessageComposer
            {
                Levels =
                [
                    new()
                    {
                        Level = 2,
                        Odds = 40,
                        Prizes =
                        [
                            new()
                            {
                                ProductCode = "eco_table1",
                                ProductType = ProductType.Wall,
                                SpriteId = 77,
                                DefinitionId = RARE,
                            },
                        ],
                    },
                ],
            }
        );

        (prizes.PopInt(), prizes.PopInt(), prizes.PopInt(), prizes.PopInt())
            .Should()
            .Be((1, 2, 40, 1));
        (prizes.PopString(), prizes.PopInt(), prizes.PopString(), prizes.PopInt())
            .Should()
            .Be(("eco_table1", 1, "i", 77));
        prizes.Remaining.Should().Be(0);
    }

    [Fact]
    public async Task The_prize_table_is_the_levels_this_hotel_has_furni_for_highest_first()
    {
        var levels = await (await GrainAsync()).GetPrizesAsync(Ct);

        levels.Select(x => (x.Level, x.Odds)).Should().Equal((2, 40), (1, 1));
        levels[0].Prizes.Should().ContainSingle().Which.DefinitionId.Should().Be(RARE);
    }

    [Fact]
    public async Task A_recycle_takes_the_furni_and_the_cost_and_gives_one_prize()
    {
        // The level 2 roll misses, then the first (only) prize of level 1.
        var result = await RecycleAsync([1, 2, 3], rolls: [7, 0]);

        result.Status.Should().Be(RecyclerFinishedType.Recycled);
        result.PrizeId.Should().Be(900);
        _granted.Should().Equal(COMMON);
        _held.Keys.Should().Equal(900);
        _duckets.Should().Be(100 - COST);
    }

    [Fact]
    public async Task With_the_hotels_prize_box_the_prize_comes_wrapped_in_one_dated_the_day_of_the_recycle()
    {
        HasThePrizeBox();

        var result = await RecycleAsync([1, 2, 3], rolls: [7, 0]);

        result.Status.Should().Be(RecyclerFinishedType.Recycled);
        result.PrizeId.Should().Be(900, "the box is what was given");
        _boxed.Should().Equal((BOX, COMMON, _time.GetUtcNow().UtcDateTime));
        _granted.Should().BeEmpty("the prize is inside the box, not loose in the inventory");
        _duckets.Should().Be(100 - COST);
    }

    [Fact]
    public async Task A_box_that_cannot_be_made_keeps_the_furni_and_gives_the_cost_back()
    {
        HasThePrizeBox();
        _prizeFails = true;

        (await RecycleAsync([1, 2, 3])).Should().Be(RecyclerResultSnapshot.Failed);

        _boxed.Should().BeEmpty();
        _held.Keys.Should().Equal(1, 2, 3);
        _duckets.Should().Be(100);
    }

    [Fact]
    public async Task A_higher_level_is_given_when_its_roll_comes_up()
    {
        await RecycleAsync([1, 2, 3], rolls: [0, 0]);

        _granted.Should().Equal(RARE);
    }

    [Theory]
    [InlineData(new[] { 1, 2 }, "one slot is empty")]
    [InlineData(new[] { 1, 2, 2 }, "one furni is in two slots")]
    [InlineData(new[] { 1, 2, 99 }, "one furni is not the player's")]
    [InlineData(new[] { 1, 2, 50 }, "one furni is not recyclable")]
    [InlineData(new[] { 1, 2, 51 }, "one furni is rented")]
    public async Task A_recycle_the_client_would_not_send_takes_nothing(int[] ids, string because)
    {
        _held[50] = (false, false);
        _held[51] = (true, true);

        var before = _held.Keys.ToList();
        var result = await RecycleAsync(ids);

        result.Should().Be(RecyclerResultSnapshot.Failed, because);
        _held.Keys.Should().Equal(before);
        _duckets.Should().Be(100);
        _granted.Should().BeEmpty();
    }

    [Fact]
    public async Task A_player_who_cannot_pay_keeps_their_furni()
    {
        _duckets = COST - 1;

        (await RecycleAsync([1, 2, 3])).Should().Be(RecyclerResultSnapshot.Failed);

        _held.Keys.Should().Equal(1, 2, 3);
        _duckets.Should().Be(COST - 1);
    }

    [Fact]
    public async Task A_prize_that_cannot_be_given_keeps_the_furni_and_gives_the_cost_back()
    {
        _prizeFails = true;

        (await RecycleAsync([1, 2, 3])).Should().Be(RecyclerResultSnapshot.Failed);

        _held.Keys.Should().Equal(1, 2, 3);
        _duckets.Should().Be(100);
    }

    [Fact]
    public async Task A_recycle_starts_the_cool_down_and_the_next_waits_for_it()
    {
        _config = Config(cooldownSeconds: 30);
        _table = [(1, 1, ["eco_fruits1"])];
        _held[4] = (true, false);
        _held[5] = (true, false);
        _held[6] = (true, false);

        var grain = await GrainAsync();

        (await grain.GetStatusAsync(Ct))
            .Should()
            .Be(
                new RecyclerStatusSnapshot { Status = RecyclerStatusType.Open, TimeoutSeconds = 0 }
            );

        // One level: the only roll picks its prize.
        Roll(0);
        (await grain.RecycleAsync([1, 2, 3], Ct)).Status.Should().Be(RecyclerFinishedType.Recycled);

        _time.Advance(TimeSpan.FromSeconds(10.5));

        (await grain.GetStatusAsync(Ct))
            .Should()
            .Be(
                new RecyclerStatusSnapshot
                {
                    Status = RecyclerStatusType.Timeout,
                    TimeoutSeconds = 20,
                }
            );
        (await grain.RecycleAsync([4, 5, 6], Ct)).Should().Be(RecyclerResultSnapshot.Failed);
        _held.Keys.Should().Contain([4, 5, 6]);

        _time.Advance(TimeSpan.FromSeconds(20));
        // One level: the only roll picks its prize.
        Roll(0);

        (await grain.RecycleAsync([4, 5, 6], Ct)).Status.Should().Be(RecyclerFinishedType.Recycled);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task A_recycler_turned_off_or_without_a_prize_is_closed(bool enabled, bool prizes)
    {
        _config = new() { Enabled = enabled, NumberOfSlots = SLOTS };
        _table = [(1, 1, [prizes ? "eco_fruits1" : "nothing"])];

        var grain = await GrainAsync();

        (await grain.GetStatusAsync(Ct)).Status.Should().Be(RecyclerStatusType.Closed);
        (await grain.RecycleAsync([1, 2, 3], Ct)).Should().Be(RecyclerResultSnapshot.Failed);
        _held.Keys.Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task A_hotel_with_no_prize_table_has_a_closed_recycler()
    {
        _table = [];

        var grain = await GrainAsync();

        (await grain.GetPrizesAsync(Ct)).Should().BeEmpty();
        (await grain.GetStatusAsync(Ct)).Status.Should().Be(RecyclerStatusType.Closed);
        (await grain.RecycleAsync([1, 2, 3], Ct)).Should().Be(RecyclerResultSnapshot.Failed);
        _held.Keys.Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task The_recycler_draws_from_the_table_as_staff_change_it()
    {
        _table = [(1, 1, ["eco_fruits1"])];

        var grain = await GrainAsync();

        (await grain.GetPrizesAsync(Ct))
            .Select(x => (x.Level, x.Odds, string.Join(",", x.Prizes.Select(p => p.ProductCode))))
            .Should()
            .Equal((1, 1, "eco_fruits1"));

        // Staff add a level and its prize: the same player's next recycle can be given it.
        await _editor.SaveLevelAsync(0, new RecyclerLevelRequest(2, 5), STAFF, Ct);

        var prize = await _editor.SavePrizeAsync(
            0,
            new RecyclerPrizeRequest(2, "eco_table1"),
            STAFF,
            Ct
        );

        (await grain.GetPrizesAsync(Ct))
            .Select(x => (x.Level, x.Odds, string.Join(",", x.Prizes.Select(p => p.ProductCode))))
            .Should()
            .Equal((2, 5, "eco_table1"), (1, 1, "eco_fruits1"));

        Roll(0, 0);
        (await grain.RecycleAsync([1, 2, 3], Ct)).Status.Should().Be(RecyclerFinishedType.Recycled);
        _granted.Should().Equal(RARE);

        // And one they take away is given no more: the level is left with nothing, and is gone.
        (await _editor.DeletePrizeAsync(prize, STAFF, Ct)).Should().BeTrue();
        (await grain.GetPrizesAsync(Ct)).Select(x => x.Level).Should().Equal(1);
    }

    [Fact]
    public async Task The_page_is_answered_to_the_session_and_a_recycle_with_its_new_status()
    {
        var harness = new PacketHarness();

        harness.Fakes.Instances[(typeof(IPlayerRecyclerGrain), (object)(long)PLAYER)] =
            await GrainAsync();

        var status = await harness.SendAsync(
            PacketHarness.Incoming("GetRecyclerStatusMessageEvent"),
            [],
            PLAYER
        );

        status.Should().ContainSingle();
        status[0].Header.Should().Be(PacketHarness.Outgoing("RecyclerStatusMessageComposer"));
        status[0].PopInt().Should().Be((int)RecyclerStatusType.Open);

        harness.Sent.Clear();
        var prizes = await harness.SendAsync(
            PacketHarness.Incoming("GetRecyclerPrizesMessageEvent"),
            [],
            PLAYER
        );

        prizes.Should().ContainSingle();
        prizes[0].Header.Should().Be(PacketHarness.Outgoing("RecyclerPrizesMessageComposer"));
        prizes[0].PopInt().Should().Be(2);

        harness.Sent.Clear();
        Roll(1, 0);
        var recycled = await harness.SendAsync(
            PacketHarness.Incoming("RecycleItemsMessageEvent"),
            PacketHarness.Payload(w => w.Int(3).Int(1).Int(2).Int(3)),
            PLAYER
        );

        recycled
            .Select(x => x.Header)
            .Should()
            .Equal(
                PacketHarness.Outgoing("RecyclerFinishedMessageComposer"),
                PacketHarness.Outgoing("RecyclerStatusMessageComposer")
            );
        (recycled[0].PopInt(), recycled[0].PopInt()).Should().Be((1, 900));
    }

    /// <summary>
    /// The client's two variables follow the settings as they are saved, so the recycler has to
    /// take the same number at once: read as the server started, it refused every set the client
    /// was told to send until the next restart.
    /// </summary>
    [Fact]
    public async Task A_number_of_slots_or_a_cost_saved_in_the_panel_applies_to_the_next_recycle()
    {
        _table = [(1, 1, ["eco_fruits1"])];

        var grain = await GrainAsync();

        Save(new() { NumberOfSlots = SLOTS - 1, DucketCost = COST + 5 });

        (await grain.RecycleAsync([1, 2, 3], Ct)).Should().Be(RecyclerResultSnapshot.Failed);

        // One level: the only roll picks its prize.
        Roll(0);
        (await grain.RecycleAsync([1, 2], Ct)).Status.Should().Be(RecyclerFinishedType.Recycled);
        _duckets.Should().Be(100 - COST - 5);
    }

    private void Save(RecyclerConfig recycler) => _options.Set(new() { Recycler = recycler });

    private static RecyclerConfig Config(int cooldownSeconds) =>
        new()
        {
            NumberOfSlots = SLOTS,
            DucketCost = COST,
            CooldownSeconds = cooldownSeconds,
        };

    /// <summary>The hotel has the furni its recycler wraps prizes in (RecyclerConfig.PrizeBox).</summary>
    private void HasThePrizeBox()
    {
        var byName = _fakes.Handlers["TryGetDefinitionByName"];

        _fakes.Handlers["TryGetDefinitionByName"] = call =>
            (string)call.Args[0]! == "ecotron_box" ? Definition(BOX, "ecotron_box") : byName(call);
    }

    private void Roll(params int[] rolls)
    {
        foreach (var roll in rolls)
            _rolls.Enqueue(roll);
    }

    private async Task<RecyclerResultSnapshot> RecycleAsync(int[] ids, int[]? rolls = null)
    {
        Roll(rolls ?? [1, 0]);

        return await (await GrainAsync()).RecycleAsync([.. ids.Select(x => (RoomObjectId)x)], Ct);
    }

    /// <summary>
    /// A player's recycler over the hotel's prize table, which staff enter first: the levels,
    /// then the furni of each.
    /// </summary>
    private async Task<IPlayerRecyclerGrain> GrainAsync()
    {
        if (!_entered)
        {
            _entered = true;

            foreach (var (level, odds, furni) in _table)
            {
                await _editor.SaveLevelAsync(0, new RecyclerLevelRequest(level, odds), STAFF, Ct);

                foreach (var name in furni)
                    await _editor.SavePrizeAsync(
                        0,
                        new RecyclerPrizeRequest(level, name),
                        STAFF,
                        Ct
                    );
            }
        }

        var grain = GrainHarness.Create(
            typeof(CatalogModule).Assembly,
            "Turbo.Catalog.Grains.PlayerRecyclerGrain",
            _fakes,
            playerId: PLAYER
        );

        Save(_config);
        RoomHarness.SetField(grain, "_config", (IOptionsMonitor<CatalogConfig>)_options);
        RoomHarness.SetField(grain, "_prizes", (IRecyclerPrizeProvider)_prizes);
        RoomHarness.SetField(grain, "_definitions", _fakes.Create<IFurnitureDefinitionProvider>());
        RoomHarness.SetField(grain, "_time", (TimeProvider)_time);
        RoomHarness.SetField(grain, "_roll", (Func<int, int>)(_ => _rolls.Dequeue()));

        return (IPlayerRecyclerGrain)grain;
    }

    /// <summary>A held furni; each is of a definition of its own (7000 + its id) unless one is named.</summary>
    private FurnitureItemSnapshot Item(int id) => Item(id, 7000 + id);

    private FurnitureItemSnapshot Item(int id, int definitionId) =>
        new()
        {
            ItemId = id,
            SpriteId = 1,
            OwnerId = PLAYER,
            OwnerName = "",
            Definition = Definition(definitionId, $"furni_{definitionId}", _held[id].Recyclable),
            StuffData = new LegacyStuffSnapshot { StuffBitmask = 0, Data = "" },
            ExtraData = "",
            SecondsToExpiration = _held[id].Rented ? 3600 : -1,
            HasRentPeriodStarted = _held[id].Rented,
            RoomId = 0,
        };

    /// <summary>The table a new hotel is offered (<c>fresh-start/recycler.sql</c>).</summary>
    [Fact]
    public async Task ANewHotelsTableIsFiveLevelsOfEcoFurni()
    {
        _fakes.Handlers["TryGetDefinitionByName"] = call =>
            Definition(COMMON, (string)call.Args[0]!);

        await SqlFiles.RunAsync(_db, "fresh-start/recycler.sql", Ct);
        await _prizes.ReloadAsync(Ct);

        var levels = _prizes.GetPrizeLevels();

        levels
            .Select(x => (x.Level, x.Odds, x.Prizes.Length))
            .Should()
            .Equal((1, 1, 5), (2, 5, 9), (3, 40, 6), (4, 200, 3), (5, 2000, 2));
        levels
            .SelectMany(x => x.Prizes)
            .Should()
            .OnlyContain(x => x.ProductCode.StartsWith("eco_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AHotelWithALevelOfItsOwnGetsNothingAddedToIt()
    {
        _db.Insert(new RecyclerLevelEntity { Level = 1, Odds = 1 });

        await SqlFiles.RunAsync(_db, "fresh-start/recycler.sql", Ct);

        await using var db = await _db.CreateDbContextAsync(Ct);

        (await db.RecyclerLevels.CountAsync(Ct)).Should().Be(1);
        (await db.RecyclerPrizes.AnyAsync(Ct)).Should().BeFalse();
    }

    private static FurnitureDefinitionSnapshot Definition(
        int id,
        string name,
        bool recyclable = true
    ) =>
        new()
        {
            Id = id,
            SpriteId = id,
            Name = name,
            ProductType = ProductType.Floor,
            FurniCategory = FurnitureCategory.Default,
            LogicName = "default",
            TotalStates = 1,
            Width = 1,
            Length = 1,
            StackHeight = Altitude.FromInt(100),
            CanStack = true,
            CanWalk = false,
            CanSit = false,
            CanLay = false,
            CanRecycle = recyclable,
            CanTrade = true,
            CanGroup = true,
            CanSell = true,
            UsagePolicy = FurnitureUsageType.Nobody,
            ExtraData = null,
        };
}
