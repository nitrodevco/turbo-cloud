using System.Collections.Immutable;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Players;
using Turbo.Database.Entities.WiredTrading;
using Turbo.Furniture.Providers;
using Turbo.Inventory.Factories;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Inventory.Factories;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Vault;
using Turbo.Primitives.Vault.Enums;
using Turbo.Primitives.WiredTrading;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Grains;
using Turbo.Primitives.WiredTrading.Snapshots;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.WiredTrading;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A wired chest keeps the furni put into it as the same rows (owned by the chest's owner and
/// in no inventory) and its credits as a balance, moves them out to whoever is given them, and
/// never takes more than it may hold.
/// </summary>
public sealed class WiredChestTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const int OWNER = 1;
    private const int ALICE = 2;
    private const int BOB = 3;
    private const int CHEST = 100;

    private const int CHAIR_DEFINITION = 1;
    private const int GOLD_DEFINITION = 2;
    private const int CHEST_DEFINITION = 3;

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly Dictionary<int, FurnitureDefinitionSnapshot> _definitions = new()
    {
        [CHAIR_DEFINITION] = Definition(CHAIR_DEFINITION, "chair"),
        [GOLD_DEFINITION] = Definition(GOLD_DEFINITION, "CF_10_goldbar"),
        [CHEST_DEFINITION] = Definition(CHEST_DEFINITION, "wf_storage_furni1"),
    };
    private readonly IInventoryFurnitureLoader _loader;

    public WiredChestTests()
    {
        _db.Insert(Player(OWNER, "owner"));
        _db.Insert(Player(ALICE, "alice"));

        foreach (var definition in _definitions.Values)
            _db.Insert(DefinitionEntity(definition));

        _db.Insert(Furni(CHEST, CHEST_DEFINITION, OWNER));

        _fakes.Handlers["TryGetDefinition"] = call =>
            call.Args[0] is int id ? _definitions.GetValueOrDefault(id) : Fakes.NotHandled;

        // The inventory hands out what it holds: the rows the player owns in no room.
        _fakes.Handlers["GetItemSnapshotsAsync"] = call =>
            Task.FromResult(InventorySnapshots((ImmutableArray<RoomObjectId>)call.Args[0]!));

        _loader = (IInventoryFurnitureLoader)
            new InventoryFurnitureLoader(
                _db,
                _fakes.Create<IFurnitureDefinitionProvider>(),
                new StuffDataFactory(NullLogger<IStuffDataFactory>.Instance),
                NullLogger<IInventoryFurnitureLoader>.Instance
            );
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Deposited_furni_belong_to_the_chest_and_leave_the_inventory()
    {
        _db.Insert(Furni(10, CHAIR_DEFINITION, ALICE));
        _db.Insert(Furni(11, CHAIR_DEFINITION, ALICE));
        var chest = await ChestAsync();

        var result = await chest.DepositAsync(Deposit(WiredChestKind.Furni, 10, 11), Ct);

        result.Failure.Should().BeNull();
        result.Summary.ItemCount.Should().Be(2);
        Rows(10, 11)
            .Should()
            .AllSatisfy(row =>
            {
                row.ChestItemEntityId.Should().Be(CHEST);
                row.PlayerEntityId.Should().Be(OWNER);
            });
        Released().Should().BeEquivalentTo([(RoomObjectId)10, (RoomObjectId)11]);
        // The owner's inventory holds the chest itself, not what is in it.
        (await _loader.LoadByPlayerIdAsync(OWNER, "owner", Ct))
            .Select(x => x.ItemId.Value)
            .Should()
            .Equal(CHEST);
    }

    [Fact]
    public async Task A_deposit_past_the_capacity_moves_nothing()
    {
        _db.Insert(Furni(10, CHAIR_DEFINITION, ALICE));
        _db.Insert(Furni(11, CHAIR_DEFINITION, ALICE));
        var chest = await ChestAsync();

        var result = await chest.DepositAsync(
            Deposit(WiredChestKind.Furni, 10, 11) with
            {
                Capacity = 1,
            },
            Ct
        );

        result.Failure.Should().Be(WiredTransactionFailureType.ExceedsCapacity);
        Rows(10, 11).Should().AllSatisfy(row => row.ChestItemEntityId.Should().BeNull());
        Released().Should().BeEmpty();
    }

    // W7 lab action.47.B6: a contract payment into a full furni chest still goes in (2/2).
    [Fact]
    public async Task A_contract_payment_past_the_capacity_goes_in()
    {
        _db.Insert(Furni(10, CHAIR_DEFINITION, ALICE));
        var chest = await ChestAsync();

        var result = await chest.DepositAsync(
            Deposit(WiredChestKind.Furni, 10) with
            {
                Capacity = 0,
                Type = WiredTransactionType.ContractPayment,
            },
            Ct
        );

        result.Failure.Should().BeNull();
        result.Summary.ItemCount.Should().Be(1);
        Rows(10).Single().ChestItemEntityId.Should().Be(CHEST);
    }

    [Fact]
    public async Task A_furni_chest_does_not_take_credit_furni()
    {
        _db.Insert(Furni(20, GOLD_DEFINITION, ALICE));
        var chest = await ChestAsync();

        var result = await chest.DepositAsync(Deposit(WiredChestKind.Furni, 20), Ct);

        result.Failure.Should().Be(WiredTransactionFailureType.Invalid);
        Rows(20).Single().ChestItemEntityId.Should().BeNull();
    }

    [Fact]
    public async Task A_chest_log_keeps_only_its_newest_transactions()
    {
        // An old transaction that moved this chest's credits and another chest's.
        const int OTHER_CHEST = 200;
        _db.Insert(
            new WiredChestTransactionEntity
            {
                Id = 1,
                RoomId = 1,
                PlayerName = "alice",
                DefinitionInfo = "",
            }
        );
        _db.Insert(Entry(1, 1, CHEST));
        _db.Insert(Entry(2, 1, OTHER_CHEST));
        _db.Insert(Furni(10, CHAIR_DEFINITION, ALICE));
        _db.Insert(Furni(11, CHAIR_DEFINITION, ALICE));
        _db.Insert(Furni(12, CHAIR_DEFINITION, ALICE));
        var chest = await ChestAsync(new WiredChestConfig { MaxLogsPerChest = 2 });

        var kept = new List<long>();
        foreach (var item in new[] { 10, 11, 12 })
            kept.Add(
                (await chest.DepositAsync(Deposit(WiredChestKind.Furni, item), Ct)).TransactionId
            );

        await using var ctx = await _db.CreateDbContextAsync(Ct);
        ctx.WiredChestTransactions.AsNoTracking()
            .Where(x => x.Entries.Any(entry => entry.ChestItemId == CHEST))
            .Select(x => x.Id)
            .Should()
            .BeEquivalentTo(kept.Skip(1));
        ctx.WiredChestTransactionEntries.AsNoTracking()
            .Where(x => x.TransactionEntityId == 1)
            .Select(x => x.ChestItemId)
            .Should()
            .Equal([OTHER_CHEST], "the other chest's log keeps its side");
        (await ctx.WiredChestTransactions.CountAsync(x => x.Id == kept[0], Ct)).Should().Be(0);
        Rows(10, 11, 12).Should().AllSatisfy(row => row.ChestItemEntityId.Should().Be(CHEST));
    }

    [Fact]
    public async Task Withdrawn_furni_go_to_the_receiver_oldest_first()
    {
        _db.Insert(Furni(10, CHAIR_DEFINITION, ALICE));
        _db.Insert(Furni(11, CHAIR_DEFINITION, ALICE));
        var chest = await ChestAsync();
        await chest.DepositAsync(Deposit(WiredChestKind.Furni, 10), Ct);
        await chest.DepositAsync(Deposit(WiredChestKind.Furni, 11), Ct);

        var result = await chest.WithdrawAsync(
            Withdraw(WiredChestKind.Furni, 1, WiredChestIterationMode.FirstInFirstOut),
            Ct
        );

        result.Failure.Should().BeNull();
        result.Summary.ItemCount.Should().Be(1);
        var given = Rows(10).Single();
        given.ChestItemEntityId.Should().BeNull();
        given.PlayerEntityId.Should().Be(ALICE);
        Rows(11).Single().ChestItemEntityId.Should().Be(CHEST);
        _fakes.Log.Of("ReceiveFurnitureAsync").Should().ContainSingle();
    }

    [Fact]
    public async Task Credit_furni_become_the_chest_balance_and_leave_through_the_wallet()
    {
        _db.Insert(Furni(20, GOLD_DEFINITION, ALICE));
        var chest = await ChestAsync();

        var deposit = await chest.DepositAsync(Deposit(WiredChestKind.Coins, 20), Ct);

        deposit.Failure.Should().BeNull();
        deposit.Summary.Coins.Should().Be(10);
        Rows(20).Should().BeEmpty();

        _fakes.Handlers["CreditAsync"] = call =>
            call.Args[2] is string ? Task.FromResult(WalletCreditResult.Applied) : Fakes.NotHandled;

        var withdrawal = await chest.WithdrawAsync(
            Withdraw(WiredChestKind.Coins, 4, WiredChestIterationMode.FirstInFirstOut),
            Ct
        );

        withdrawal.Failure.Should().BeNull();
        withdrawal.Summary.Coins.Should().Be(6);
        var credit = _fakes.Log.Of("CreditAsync").Single();
        credit.Args[1].Should().Be(4);
        credit.Args[2].Should().Be($"wiredchest:{withdrawal.TransactionId}");

        // A fresh grain reads the balance the database kept.
        (await (await ChestAsync()).GetSummaryAsync(Settings(WiredChestKind.Coins), Ct))
            .Coins.Should()
            .Be(6);
    }

    [Fact]
    public async Task Credits_wired_gives_wait_in_the_receivers_earnings_not_the_purse()
    {
        // Official client capture 2026-10-24, wired matrix action.45.R3: Give Currency with
        // earnings category 11 left the receiver's purse as it was and filed the credit under
        // the earnings window's Games row.
        _db.Insert(Furni(20, GOLD_DEFINITION, ALICE));
        var chest = await ChestAsync();
        await chest.DepositAsync(Deposit(WiredChestKind.Coins, 20), Ct);

        _fakes.Handlers["DepositQuietlyAsync"] = _ => Task.FromResult(true);

        var withdrawal = await chest.WithdrawAsync(
            Withdraw(WiredChestKind.Coins, 4, WiredChestIterationMode.FirstInFirstOut) with
            {
                Type = WiredTransactionType.Wired,
                EarningsCategory = VaultRewardCategoryType.Games,
            },
            Ct
        );

        withdrawal.Failure.Should().BeNull();
        withdrawal.Summary.Coins.Should().Be(6);
        _fakes.Log.Of("CreditAsync").Should().BeEmpty();
        _fakes
            .Log.Of("DepositQuietlyAsync")
            .Single()
            .Args.Take(5)
            .Should()
            .Equal(
                (PlayerId)ALICE,
                VaultRewardCategoryType.Games,
                VaultRewardType.Credits,
                4,
                $"wiredchest:{withdrawal.TransactionId}"
            );
    }

    [Fact]
    public async Task A_withdrawal_the_wallet_refuses_puts_the_credits_back()
    {
        _db.Insert(Furni(20, GOLD_DEFINITION, ALICE));
        var chest = await ChestAsync();
        await chest.DepositAsync(Deposit(WiredChestKind.Coins, 20), Ct);

        _fakes.Handlers["CreditAsync"] = call =>
            call.Args[2] is string
                ? Task.FromResult(WalletCreditResult.Rejected)
                : Fakes.NotHandled;

        var withdrawal = await chest.WithdrawAsync(
            Withdraw(WiredChestKind.Coins, 4, WiredChestIterationMode.FirstInFirstOut),
            Ct
        );

        withdrawal.Failure.Should().Be(WiredTransactionFailureType.InternalError);
        withdrawal.Summary.Coins.Should().Be(10);
    }

    // The chest's debit is committed before the wallet is asked. A wallet call that threw (a
    // timeout, its database down) left the grain with the exception: the credits were out of
    // the chest, nobody had them, and nothing put them back.
    [Fact]
    public async Task A_withdrawal_whose_credit_keeps_throwing_puts_the_credits_back()
    {
        _db.Insert(Furni(20, GOLD_DEFINITION, ALICE));
        var chest = await ChestAsync();
        await chest.DepositAsync(Deposit(WiredChestKind.Coins, 20), Ct);

        _fakes.Handlers["CreditAsync"] = call =>
            call.Args[2] is string
                ? Task.FromException<WalletCreditResult>(new TimeoutException("wallet"))
                : Fakes.NotHandled;

        var withdrawal = await chest.WithdrawAsync(
            Withdraw(WiredChestKind.Coins, 4, WiredChestIterationMode.FirstInFirstOut),
            Ct
        );

        withdrawal.Failure.Should().Be(WiredTransactionFailureType.InternalError);
        withdrawal.Summary.Coins.Should().Be(10);
        _fakes.Log.Of("CreditAsync").Should().HaveCount(2, "it is tried once more");
        (await (await ChestAsync()).GetSummaryAsync(Settings(WiredChestKind.Coins), Ct))
            .Coins.Should()
            .Be(10);
    }

    [Fact]
    public async Task A_withdrawal_whose_credit_throws_once_is_paid_under_the_same_reference()
    {
        _db.Insert(Furni(20, GOLD_DEFINITION, ALICE));
        var chest = await ChestAsync();
        await chest.DepositAsync(Deposit(WiredChestKind.Coins, 20), Ct);

        var calls = 0;
        _fakes.Handlers["CreditAsync"] = call =>
            call.Args[2] is not string ? Fakes.NotHandled
            : ++calls == 1 ? Task.FromException<WalletCreditResult>(new TimeoutException("wallet"))
            : Task.FromResult(WalletCreditResult.Applied);

        var withdrawal = await chest.WithdrawAsync(
            Withdraw(WiredChestKind.Coins, 4, WiredChestIterationMode.FirstInFirstOut),
            Ct
        );

        withdrawal.Failure.Should().BeNull();
        withdrawal.Summary.Coins.Should().Be(6);
        _fakes
            .Log.Of("CreditAsync")
            .Select(x => x.Args[2])
            .Should()
            .Equal(
                $"wiredchest:{withdrawal.TransactionId}",
                $"wiredchest:{withdrawal.TransactionId}"
            );
    }

    // The rows are committed before the receiver's inventory is told. A tell that threw reached
    // the room as a move that had not happened, so it went on counting what the chest held before.
    [Fact]
    public async Task A_withdrawal_that_cannot_tell_the_inventory_is_still_a_withdrawal()
    {
        _db.Insert(Furni(10, CHAIR_DEFINITION, ALICE));
        var chest = await ChestAsync();
        await chest.DepositAsync(Deposit(WiredChestKind.Furni, 10), Ct);

        _fakes.Handlers["ReceiveFurnitureAsync"] = _ =>
            Task.FromException(new TimeoutException("inventory"));

        var result = await chest.WithdrawAsync(
            Withdraw(WiredChestKind.Furni, 1, WiredChestIterationMode.FirstInFirstOut),
            Ct
        );

        result.Failure.Should().BeNull();
        result.Summary.ItemCount.Should().Be(0);
        Rows(10).Single().ChestItemEntityId.Should().BeNull();
    }

    // Five asked of a chest of two gave the two, without an error (official client capture
    // 2026-12-25, qlab-ctx64); wired gets what it asks for or nothing. Ours refused both.
    [Theory]
    [InlineData(WiredTransactionType.Manual, null, 0)]
    [InlineData(WiredTransactionType.Wired, WiredTransactionFailureType.InsufficientFunds, 2)]
    public async Task A_player_who_asks_for_more_than_there_is_takes_all_of_it(
        WiredTransactionType type,
        WiredTransactionFailureType? failure,
        int left
    )
    {
        var chest = await HoldingAsync([9], [10]);

        var result = await chest.WithdrawAsync(
            Withdraw(WiredChestKind.Furni, 5, WiredChestIterationMode.FirstInFirstOut) with
            {
                Type = type,
            },
            Ct
        );

        result.Failure.Should().Be(failure);
        result.Summary.ItemCount.Should().Be(left);
        Rows(9, 10).Count(x => x.ChestItemEntityId == CHEST).Should().Be(left);
    }

    // Official client capture 2026-12-25 (qlab-ctx69 and ctx70): credits paid to a contract go into
    // a chest without room for them, as furni do, and a deposit by hand does not. Ours refused both.
    [Theory]
    [InlineData(WiredTransactionType.ContractPayment, null, 10)]
    [InlineData(WiredTransactionType.ContractTrade, null, 10)]
    [InlineData(WiredTransactionType.Manual, WiredTransactionFailureType.ExceedsCapacity, 0)]
    public async Task Credits_paid_to_a_contract_go_in_past_the_capacity(
        WiredTransactionType type,
        WiredTransactionFailureType? failure,
        int held
    )
    {
        _db.Insert(Furni(20, GOLD_DEFINITION, ALICE));
        var chest = await ChestAsync();

        var result = await chest.DepositAsync(
            Deposit(WiredChestKind.Coins, 20) with
            {
                Capacity = 1,
                Type = type,
            },
            Ct
        );

        result.Failure.Should().Be(failure);
        result.Summary.Coins.Should().Be(held);
    }

    // No ducks asked of a chest of one, and no credits of an empty one, were answered 10 (official
    // client capture 2026-12-25, qlab-ctx68). Ours said 6.
    [Fact]
    public async Task A_player_who_asks_for_none_is_told_10()
    {
        var chest = await HoldingAsync([9]);

        var result = await chest.WithdrawAsync(
            Withdraw(WiredChestKind.Furni, 0, WiredChestIterationMode.FirstInFirstOut),
            Ct
        );

        result.Failure.Should().Be(WiredTransactionFailureType.Empty);
        result.Summary.ItemCount.Should().Be(1);
    }

    // Official client capture 2026-12-25 (qlab-ctx55): of furni put in with one deposit, the one
    // with the newest id counts as the first in, whatever order they were offered in (two at
    // once offered both ways round, and four at once). Ours went by the oldest id.
    [Theory]
    [InlineData(WiredChestIterationMode.FirstInFirstOut, false, new[] { 9, 12, 11, 10 })]
    [InlineData(WiredChestIterationMode.FirstInFirstOut, true, new[] { 9, 12, 11, 10 })]
    [InlineData(WiredChestIterationMode.LastInFirstOut, false, new[] { 10, 11, 12, 9 })]
    [InlineData(WiredChestIterationMode.LastInFirstOut, true, new[] { 10, 11, 12, 9 })]
    public async Task Of_one_deposit_the_newest_furni_counts_as_the_first_in(
        WiredChestIterationMode order,
        bool reloaded,
        int[] leaving
    )
    {
        var chest = await HoldingAsync([9], [11, 10, 12]);

        if (reloaded)
            chest = await ChestAsync();

        var left = new List<int>();

        while (left.Count < leaving.Length)
        {
            (await chest.WithdrawAsync(Withdraw(WiredChestKind.Furni, 1, order), Ct))
                .Failure.Should()
                .BeNull();
            left.Add(
                Rows(leaving).Single(x => x.ChestItemEntityId is null && !left.Contains(x.Id)).Id
            );
        }

        left.Should().Equal(leaving);
    }

    // Official client capture 2026-12-25 (qlab-ctx58): with a trade open that gives two of three
    // furni, a give took the third and the next one found nothing. Ours gave the trade's away.
    [Fact]
    public async Task What_a_trade_has_set_aside_is_not_given_by_anything_else_wired()
    {
        var chest = await HoldingAsync([10], [11], [12]);

        var hold = await chest.HoldAsync(BOB, Chairs(2), Ct);
        var give = Withdraw(WiredChestKind.Furni, 1, WiredChestIterationMode.FirstInFirstOut) with
        {
            Type = WiredTransactionType.Wired,
        };

        hold.Items.Select(x => x.ItemId.Value).Should().Equal(10, 11);
        hold.Missing.Nodes.Should().BeEmpty();
        (await FreeAsync(chest, tradeOf: null)).Should().Be(1);
        (await FreeAsync(chest, tradeOf: BOB)).Should().Be(3);

        (await chest.WithdrawAsync(give, Ct)).Failure.Should().BeNull();
        (await chest.WithdrawAsync(give, Ct)).Failure.Should().NotBeNull();

        InChest().Should().Equal(10, 11);

        // The trade over, they are the chest's to give again.
        await chest.ReleaseHoldAsync(BOB, Ct);
        (await chest.WithdrawAsync(give, Ct)).Failure.Should().BeNull();
        InChest().Should().Equal(11);
        CancelledTrades().Should().BeEmpty();
    }

    [Fact]
    public async Task A_trade_going_through_takes_the_furni_it_showed()
    {
        var chest = await HoldingAsync([10], [11], [12]);

        await chest.HoldAsync(ALICE, Chairs(1), Ct);

        var result = await chest.WithdrawAsync(
            Withdraw(WiredChestKind.Furni, 1, WiredChestIterationMode.LastInFirstOut) with
            {
                Type = WiredTransactionType.ContractTrade,
                FromHold = true,
            },
            Ct
        );

        result.Failure.Should().BeNull();
        InChest().Should().Equal(11, 12);
        CancelledTrades().Should().BeEmpty();
    }

    // A second trade is offered only what the first left, and an offer that shrinks gives back.
    [Fact]
    public async Task A_new_hold_takes_the_place_of_the_players_own_and_leaves_the_others()
    {
        var chest = await HoldingAsync([10], [11], [12]);

        await chest.HoldAsync(ALICE, Chairs(2), Ct);
        var short_ = await chest.HoldAsync(BOB, Chairs(2), Ct);

        short_.Items.Select(x => x.ItemId.Value).Should().Equal(12);
        short_.Missing.Nodes.Single().Amount.Should().Be(1);

        await chest.HoldAsync(ALICE, Chairs(1), Ct);
        (await chest.HoldAsync(BOB, Chairs(2), Ct)).Missing.Nodes.Should().BeEmpty();
    }

    // Official client capture 2026-12-25 (qlab-ctx58): the owner's "withdraw all" took the furni
    // of the open trade, which was cancelled with 7 at once.
    [Theory]
    [InlineData(1, new[] { 10, 11 }, 0)]
    [InlineData(3, new int[0], 1)]
    public async Task The_owner_withdrawing_a_trades_furni_cancels_the_trade(
        int amount,
        int[] staying,
        int cancelled
    )
    {
        var chest = await HoldingAsync([10], [11], [12]);

        await chest.HoldAsync(BOB, Chairs(2), Ct);
        await chest.WithdrawAsync(
            Withdraw(WiredChestKind.Furni, amount, WiredChestIterationMode.FirstInFirstOut),
            Ct
        );

        // What no trade waits for goes first (inferred).
        InChest().Should().Equal(staying);
        CancelledTrades()
            .Should()
            .Equal(Enumerable.Repeat(WiredTransactionFailureType.FundsGone, cancelled));
    }

    [Fact]
    [Trait("evidence", "inferred")]
    public async Task Credits_set_aside_for_a_trade_are_not_given_and_the_owner_may_take_them()
    {
        _db.Insert(Furni(10, GOLD_DEFINITION, ALICE));
        var chest = await ChestAsync();
        await chest.DepositAsync(Deposit(WiredChestKind.Coins, 10), Ct);
        var give = Withdraw(WiredChestKind.Coins, 5, WiredChestIterationMode.FirstInFirstOut) with
        {
            Type = WiredTransactionType.Wired,
        };

        var hold = await chest.HoldAsync(
            BOB,
            new()
            {
                Nodes =
                [
                    new()
                    {
                        Type = TradeRequirementNodeType.Coin,
                        Amount = 6,
                        ItemType = null,
                    },
                ],
            },
            Ct
        );

        hold.Coins.Should().Be(6);
        (await chest.WithdrawAsync(give, Ct))
            .Failure.Should()
            .Be(WiredTransactionFailureType.InsufficientFunds);
        (await chest.WithdrawAsync(give with { Amount = 4 }, Ct)).Failure.Should().BeNull();
        CancelledTrades().Should().BeEmpty();

        (
            await chest.WithdrawAsync(
                Withdraw(WiredChestKind.Coins, 1, WiredChestIterationMode.FirstInFirstOut),
                Ct
            )
        )
            .Failure.Should()
            .BeNull();
        CancelledTrades().Should().Equal(WiredTransactionFailureType.FundsGone);
    }

    /// <summary>A chest holding chairs of these ids, one deposit after the other.</summary>
    private async Task<IWiredChestGrain> HoldingAsync(params int[][] deposits)
    {
        foreach (var id in deposits.SelectMany(x => x))
            _db.Insert(Furni(id, CHAIR_DEFINITION, ALICE));

        var chest = await ChestAsync();

        foreach (var ids in deposits)
            (await chest.DepositAsync(Deposit(WiredChestKind.Furni, ids), Ct))
                .Failure.Should()
                .BeNull();

        return chest;
    }

    private static async Task<int> FreeAsync(IWiredChestGrain chest, PlayerId? tradeOf) =>
        (await chest.GetFreeContentsAsync(Settings(WiredChestKind.Furni), tradeOf, Ct)).ItemCount;

    private List<int> InChest()
    {
        using var ctx = _db.CreateDbContext();

        return
        [
            .. ctx
                .Furnitures.AsNoTracking()
                .Where(x => x.ChestItemEntityId == CHEST)
                .OrderBy(x => x.Id)
                .Select(x => x.Id),
        ];
    }

    private IEnumerable<WiredTransactionFailureType> CancelledTrades() =>
        _fakes
            .Log.Of(nameof(IWiredTradeGrain.CancelAsync))
            .Select(x => (WiredTransactionFailureType)x.Args[0]!);

    private static TradeRequirementRuleSnapshot Chairs(int amount) =>
        new()
        {
            Nodes =
            [
                new()
                {
                    Type = TradeRequirementNodeType.Furni,
                    Amount = amount,
                    ItemType = new()
                    {
                        IsWallItem = false,
                        TypeId = 1000 + CHAIR_DEFINITION,
                        LegacyPosterId = "",
                    },
                },
            ],
        };

    private async Task<IWiredChestGrain> ChestAsync(WiredChestConfig? config = null)
    {
        var grain = GrainHarness.Create<WiredChestGrain>(_fakes, _db);

        if (config is not null)
            GrainHarness.Replace(grain, config);

        GrainHarness.Replace(grain, new WiredChestLiveState { ChestId = CHEST });
        GrainHarness.Replace(grain, _fakes.Create<IFurnitureDefinitionProvider>());
        GrainHarness.Replace(grain, _loader);
        GrainHarness.Replace(grain, _fakes.Create<IIncomeRewardService>());

        await ((Orleans.Grain)grain).OnActivateAsync(default);

        return (IWiredChestGrain)grain;
    }

    private IEnumerable<RoomObjectId> Released() =>
        _fakes
            .Log.Of("ReleaseFurnitureAsync")
            .SelectMany(call => (ImmutableArray<RoomObjectId>)call.Args[0]!);

    private List<FurnitureEntity> Rows(params int[] ids)
    {
        using var ctx = _db.CreateDbContext();

        return [.. ctx.Furnitures.AsNoTracking().Where(x => ids.Contains(x.Id)).OrderBy(x => x.Id)];
    }

    private ImmutableArray<FurnitureItemSnapshot> InventorySnapshots(
        ImmutableArray<RoomObjectId> ids
    )
    {
        using var ctx = _db.CreateDbContext();
        var wanted = ids.Select(x => x.Value).ToList();

        return
        [
            .. ctx
                .Furnitures.AsNoTracking()
                .Where(x =>
                    wanted.Contains(x.Id) && x.RoomEntityId == null && x.ChestItemEntityId == null
                )
                .OrderBy(x => x.Id)
                .AsEnumerable()
                .Select(x => new FurnitureItemSnapshot
                {
                    ItemId = x.Id,
                    SpriteId = _definitions[x.FurnitureDefinitionEntityId].SpriteId,
                    OwnerId = x.PlayerEntityId,
                    OwnerName = "alice",
                    Definition = _definitions[x.FurnitureDefinitionEntityId],
                    StuffData = new LegacyStuffSnapshot { StuffBitmask = 0, Data = "" },
                    ExtraData = "",
                    SecondsToExpiration = 0,
                    HasRentPeriodStarted = false,
                    RoomId = 0,
                }),
        ];
    }

    private static WiredChestSettingsSnapshot Settings(WiredChestKind kind) =>
        new()
        {
            Kind = kind,
            OwnerId = OWNER,
            RoomId = 1,
            IsStarter = false,
            PreviewMode = WiredChestPreviewMode.None,
            PreviewAmount = 1,
        };

    private static WiredChestDepositRequest Deposit(WiredChestKind kind, params int[] itemIds) =>
        new()
        {
            Chest = Settings(kind),
            DepositorId = ALICE,
            DepositorName = "alice",
            ItemIds = [.. itemIds.Select(RoomObjectId.Parse)],
            Capacity = 1000,
            Type = WiredTransactionType.Manual,
            DefinitionInfo = "",
        };

    private static WiredChestWithdrawRequest Withdraw(
        WiredChestKind kind,
        int amount,
        WiredChestIterationMode order
    ) =>
        new()
        {
            Chest = Settings(kind),
            ReceiverId = ALICE,
            ReceiverName = "alice",
            Amount = amount,
            ItemType = null,
            Order = order,
            Type = WiredTransactionType.Manual,
            DefinitionInfo = "",
        };

    private static FurnitureDefinitionSnapshot Definition(int id, string name) =>
        new()
        {
            Id = id,
            SpriteId = 1000 + id,
            Name = name,
            ProductType = ProductType.Floor,
            FurniCategory = FurnitureCategory.Default,
            LogicName = "default_floor",
            TotalStates = 2,
            Width = 1,
            Length = 1,
            StackHeight = Altitude.FromInt(100),
            CanStack = true,
            CanWalk = false,
            CanSit = false,
            CanLay = false,
            CanRecycle = true,
            CanTrade = true,
            CanGroup = true,
            CanSell = true,
            UsagePolicy = FurnitureUsageType.Everybody,
            ExtraData = null,
        };

    private static FurnitureDefinitionEntity DefinitionEntity(
        FurnitureDefinitionSnapshot definition
    ) =>
        new()
        {
            Id = definition.Id,
            SpriteId = definition.SpriteId,
            Name = definition.Name,
            ProductType = definition.ProductType,
            FurniCategory = definition.FurniCategory,
            Logic = definition.LogicName,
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

    private static PlayerEntity Player(int id, string name) =>
        new()
        {
            Id = id,
            Name = name,
            Figure = "hd-180-1",
            Gender = AvatarGenderType.Male,
            PlayerStatus = PlayerStatusType.Offline,
        };

    private static WiredChestTransactionEntryEntity Entry(
        int id,
        long transactionId,
        int chestId
    ) =>
        new()
        {
            Id = id,
            TransactionEntityId = transactionId,
            ChestItemId = chestId,
            IsCoins = true,
            PosterId = "",
            Count = 1,
        };

    private static FurnitureEntity Furni(int id, int definitionId, int ownerId) =>
        new()
        {
            Id = id,
            PlayerEntityId = ownerId,
            FurnitureDefinitionEntityId = definitionId,
        };
}
