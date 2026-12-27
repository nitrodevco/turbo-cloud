using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Trading.Enums;
using Turbo.Primitives.WiredTrading;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Grains;
using Turbo.Primitives.WiredTrading.Snapshots;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredTrading;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The wired chest boxes as Habbo answered them (official client capture 2026-10-24, build
/// WIN63-202610201032, one account without the trading pass in its own room; wired matrix W7,
/// case ids in each test). A box that cannot start tells only the room (the <c>wired.error</c>
/// bubble); locked chests answer 15; a user who may not trade answers 8 before anything about
/// the chests' contents, and only a contract transaction that started fires Transaction Failed.
/// The chest conditions fold each chest, or each item type, with the furni quantifier.
/// </summary>
public sealed class WiredChestLabAnswersTests
{
    private const int USER = 5;
    private const int BOX = 2;
    private const int CHEST = 30;
    private const int CONTRACT = 31;
    private const int LAMP = 32;
    private const int CHEST_COINS = 500;
    private const string TRANSACTION_FAILURE = "${room.error.wired.transaction_failure}";

    private const int LESS = 0;
    private const int EQUAL = 1;
    private const int GREATER = 2;
    private const int GREATER_OR_EQUAL = 5;
    private const int ALL = 0;
    private const int ANY = 1;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(8, 8);
    private readonly List<int?> _withdrawn = [];

    // condition.45.R1: no chest picked, 8 of 8. condition.45.R1b: one picked empty chest, 8 of 8.
    [Theory]
    [InlineData(false, ALL, GREATER, true)]
    [InlineData(false, ALL, EQUAL, true)]
    [InlineData(false, ANY, GREATER, false)]
    [InlineData(false, ANY, EQUAL, false)]
    [InlineData(true, ALL, EQUAL, true)]
    [InlineData(true, ALL, GREATER, false)]
    [InlineData(true, ALL, LESS, false)]
    [InlineData(true, ALL, GREATER_OR_EQUAL, true)]
    public async Task Chest_has_amount_folds_the_picked_chests_with_its_quantifier(
        bool chestPicked,
        int quantifier,
        int comparison,
        bool passes
    )
    {
        AddChest(locked: false, coins: 0);
        var condition = _room.AddBox<WiredConditionChestHasItems>(
            BOX,
            0,
            0,
            "wf_cnd_chest_has_items"
        );

        (
            await _room.SaveAsync<UpdateConditionMessage>(
                BOX,
                intParams: [0, 0, -20, comparison],
                stuffIds: chestPicked ? [CHEST] : [],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                    [WiredFurniSourceType.SelectorItems],
                ],
                playerSources:
                [
                    [WiredPlayerSourceType.TriggeredUser],
                ],
                definitionSpecifics: [quantifier],
                variableIds: ["n"]
            )
        )
            .Should()
            .BeTrue();

        condition.GetQuantifierType().Should().Be((byte)WiredQuantifierType.Furni);
        condition.Evaluate(Context()).Should().Be(passes);
    }

    // condition.46.R1 (a lamp type, an empty furni chest), R1b (no type picked), R1c (no chest
    // picked), 2 of 2 each, quantifier All.
    [Theory]
    [InlineData(true, true, EQUAL, true)]
    [InlineData(true, true, GREATER, false)]
    [InlineData(false, true, GREATER, true)]
    [InlineData(true, false, GREATER, false)]
    public async Task Chest_has_item_types_folds_the_types_counted_over_all_chests(
        bool typePicked,
        bool chestPicked,
        int comparison,
        bool passes
    )
    {
        _room.AddFloorItem(LAMP, 3, 3);
        _room.AddFloorItem(CHEST, 4, 4, "wired_chest_furni", createLogic: (factory, ctx) =>
            new FurnitureWiredFurniChestLogic(factory, ctx)
        );
        var condition = _room.AddBox<WiredConditionChestHasItemTypes>(
            BOX,
            0,
            0,
            "wf_cnd_chest_has_item_type"
        );

        (
            await _room.SaveAsync<UpdateConditionMessage>(
                BOX,
                intParams: [0, 0, -20, comparison],
                stuffIds: typePicked ? [LAMP] : [],
                stuffIds2: chestPicked ? [CHEST] : [],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                    [WiredFurniSourceType.SecondaryItems],
                    [WiredFurniSourceType.TriggeredItem],
                ],
                playerSources:
                [
                    [WiredPlayerSourceType.TriggeredUser],
                ],
                definitionSpecifics: [ALL],
                variableIds: ["n"]
            )
        )
            .Should()
            .BeTrue();

        condition.Evaluate(Context()).Should().Be(passes);
    }

    // action.45.R1b (no chest picked, bubbles only >= ~21 s apart) and action.45.R1 (the user
    // selection empty): no WiredTransactionFail, one bubble for two fires 2.4 s apart.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Give_currency_with_nothing_to_give_from_or_to_tells_only_the_room(
        bool chestPicked,
        bool userSelected
    )
    {
        AddChest(locked: false, coins: CHEST_COINS);
        var box = await AddGiveCurrencyAsync(chestPicked ? [CHEST] : [], mode: 0);
        var ctx = ExecutionContext(userSelected);

        await box.ExecuteAsync(ctx, Ct);
        _room.Harness.Clock.AdvanceMs(2400);
        await box.ExecuteAsync(ctx, Ct);

        _room.Harness.Fakes.Sent<WiredTransactionFailMessageComposer>().Should().BeEmpty();
        Notices().Should().Equal(TRANSACTION_FAILURE);
        _withdrawn.Should().BeEmpty();
    }

    // action.45.B1: a locked credit chest answers 15 on every fire, the bubble on the first.
    [Fact]
    public async Task Give_currency_from_a_locked_chest_tells_the_user_15_every_time()
    {
        AddChest(locked: true, coins: CHEST_COINS);
        var box = await AddGiveCurrencyAsync([CHEST], mode: 0);
        var ctx = ExecutionContext(userSelected: true);

        await box.ExecuteAsync(ctx, Ct);
        _room.Harness.Clock.AdvanceMs(2400);
        await box.ExecuteAsync(ctx, Ct);

        Failures()
            .Should()
            .Equal(
                WiredTransactionFailureType.NoOrLockedChests,
                WiredTransactionFailureType.NoOrLockedChests
            );
        Notices().Should().Equal(TRANSACTION_FAILURE);
    }

    // action.46.B1d (2/2, give furni, 2026-10-25T05-02-44): an empty chest and a user who may
    // trade: 6 to the user and the bubble. Ours told the user nothing. The credit box did the same
    // (official client capture 2026-12-25, qlab-ctx67).
    [Fact]
    public async Task Give_from_an_empty_chest_tells_the_user_6_and_the_room()
    {
        AddChest(locked: false, coins: 0);
        var box = await AddGiveCurrencyAsync([CHEST], mode: 0);

        (await box.ExecuteAsync(ExecutionContext(userSelected: true), Ct)).Should().BeFalse();

        Failures().Should().Equal(WiredTransactionFailureType.InsufficientFunds);
        Notices().Should().Equal(TRANSACTION_FAILURE);
        _withdrawn.Should().BeEmpty();
    }

    // Official client capture 2026-12-25 (qlab-ctx55, the furni box, and ctx67, the credit box on
    // an empty chest): more than the chest holds is 6 and gives nothing, everything of an empty
    // chest is 10. Ours gave what there was, and told 6 for the empty one.
    [Theory]
    [InlineData(5, 0, 10, WiredTransactionFailureType.InsufficientFunds)]
    [InlineData(0, 1, 1, WiredTransactionFailureType.Empty)]
    public async Task A_give_the_chest_cannot_cover_gives_nothing(
        int held,
        int mode,
        int amount,
        WiredTransactionFailureType told
    )
    {
        AddChest(locked: false, coins: held);
        var box = await AddGiveCurrencyAsync([CHEST], mode, amount);

        (await box.ExecuteAsync(ExecutionContext(userSelected: true), Ct)).Should().BeFalse();

        Failures().Should().Equal(told);
        Notices().Should().Equal(TRANSACTION_FAILURE);
        _withdrawn.Should().BeEmpty();
    }

    // The client's text for 16 says everything cannot be given to several users; that each of
    // them is told is inferred. Ours gave it all to the first.
    [Fact]
    [Trait("evidence", "inferred")]
    public async Task Everything_is_not_given_to_several_users()
    {
        const int OTHER = 6;

        AddChest(locked: false, coins: CHEST_COINS);
        var box = await AddGiveCurrencyAsync([CHEST], mode: 1);
        var ctx = ExecutionContext(userSelected: true);
        _room.Enter(OTHER, 2, 1);
        ctx.Selected.SelectedAvatarIds.Add(OTHER);

        (await box.ExecuteAsync(ctx, Ct)).Should().BeFalse();

        Failures()
            .Should()
            .Equal(
                WiredTransactionFailureType.CantGiveAllToMultipleUsers,
                WiredTransactionFailureType.CantGiveAllToMultipleUsers
            );
        _withdrawn.Should().BeEmpty();
    }

    // Official client capture 2026-12-25 (qlab-ctx58): while a trade was open a give passed over
    // what it had set aside. Ours counted the whole chest.
    [Theory]
    [InlineData(7, new[] { 7 })]
    [InlineData(0, new int[0])]
    public async Task A_give_counts_only_what_no_open_trade_has_set_aside(int free, int[] given)
    {
        AddChest(locked: false, coins: CHEST_COINS);
        OpenTransaction();
        _room.Harness.Fakes.Handlers[nameof(IWiredChestGrain.GetFreeContentsAsync)] = _ =>
            Task.FromResult(WiredChestSummarySnapshot.Empty with { Coins = free });
        var box = await AddGiveCurrencyAsync([CHEST], mode: 1);

        await box.ExecuteAsync(ExecutionContext(userSelected: true), Ct);

        _withdrawn.Should().Equal(given.Select(x => (int?)x));
        Failures().Should().Equal(given.Length > 0 ? [] : [WiredTransactionFailureType.Empty]);
    }

    // Official client capture 2026-12-25 (qlab-ctx56): a locked chest told the user 15, the room
    // counted it and Transaction Failed fired with 15. Ours never fired the trigger.
    [Fact]
    public async Task An_initiate_transaction_on_a_locked_chest_fails_with_15()
    {
        AddChest(locked: true, coins: CHEST_COINS);
        AddReward(coins: 5);
        var box = await AddInitiateTransactionAsync([CHEST], [CONTRACT]);
        var heard = Listen();

        await box.ExecuteAsync(ExecutionContext(userSelected: true), Ct);

        Failures().Should().Equal(WiredTransactionFailureType.NoOrLockedChests);
        Notices().Should().Equal(TRANSACTION_FAILURE);
        heard
            .OfType<WiredTransactionFailedEvent>()
            .Select(x => x.Reason)
            .Should()
            .Equal(WiredTransactionFailureType.NoOrLockedChests);
    }

    // Official client capture 2026-12-25 (qlab-ctx56, furni): a reward of five out of a chest of
    // one is 6, for the user, the room and the trigger. Ours said 7.
    [Fact]
    public async Task A_reward_the_chests_cannot_cover_fails_with_6()
    {
        AddChest(locked: false, coins: 4);
        AddReward(coins: 5);
        var box = await AddInitiateTransactionAsync([CHEST], [CONTRACT]);
        var heard = Listen();

        await box.ExecuteAsync(ExecutionContext(userSelected: true), Ct);

        Failures().Should().Equal(WiredTransactionFailureType.InsufficientFunds);
        Notices().Should().Equal(TRANSACTION_FAILURE);
        heard
            .OfType<WiredTransactionFailedEvent>()
            .Select(x => x.Reason)
            .Should()
            .Equal(WiredTransactionFailureType.InsufficientFunds);
        _withdrawn.Should().BeEmpty();
    }

    // A user who left with a deposit open, before and after Accept, had it cancelled with 0 about
    // 30 ms later and kept the offered furni (official client capture 2026-12-25, qlab-ctx62, 3
    // of 3).
    [Fact]
    public async Task Leaving_the_room_cancels_the_users_open_deposit()
    {
        AddChest(locked: false, coins: 0);
        // The furni in the room are player 1's, and only the owner may deposit.
        _room.Enter(USER, 1, 1, playerId: 1);
        var playerId = _room.Avatars[USER].PlayerId;

        await _room.Harness.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(playerId, 1),
            CHEST,
            new StartChestDepositInteraction(),
            Ct
        );
        _room
            .Harness.Fakes.Log.Of(nameof(IWiredTradeGrain.StartChestDepositAsync))
            .Should()
            .ContainSingle();
        OpenTransaction(playerId, contractId: null);

        await _room.Harness.Room.RemoveAvatarFromPlayerAsync(
            ActionContext.CreateForPlayer(playerId, 1),
            playerId,
            Ct
        );

        _room
            .Harness.Fakes.Log.Of(nameof(IWiredTradeGrain.CancelAsync))
            .Select(x => x.Args[0])
            .Should()
            .Equal(WiredTransactionFailureType.UserCancelled);
    }

    // action.45.B1b (an amount and everything, 4 of 4): the user may not trade, so 8 comes before
    // anything about what the chest holds, and no bubble.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Give_currency_to_a_user_who_may_not_trade_tells_them_8(int mode)
    {
        AddChest(locked: false, coins: CHEST_COINS);
        var box = await AddGiveCurrencyAsync([CHEST], mode);
        _room.Harness.Fakes.Handlers["GetTradeStandingAsync"] = _ =>
            Task.FromResult(TradeStandingType.Locked);

        (await box.ExecuteAsync(ExecutionContext(userSelected: true), Ct)).Should().BeFalse();

        Failures().Should().Equal(WiredTransactionFailureType.UserCantTrade);
        Notices().Should().BeEmpty();
        _withdrawn.Should().BeEmpty();
    }

    // action.47.B1 (4 of 4): a credit chest and a fresh payment contract, the user may not trade:
    // 8 to the user and Transaction Failed for that user with reason 8; no trade window.
    [Fact]
    public async Task A_started_contract_transaction_fails_with_8_and_fires_transaction_failed()
    {
        AddChest(locked: false, coins: 0);
        _room.AddFloorItem(CONTRACT, 5, 5, "wired_contract_payment", createLogic: (factory, ctx) =>
            new FurnitureWiredPaymentContractLogic(factory, ctx)
        );
        var box = await AddInitiateTransactionAsync([CHEST], [CONTRACT]);
        _room.Harness.Fakes.Handlers["GetTradeStandingAsync"] = _ =>
            Task.FromResult(TradeStandingType.Locked);
        var heard = Listen();

        await box.ExecuteAsync(ExecutionContext(userSelected: true), Ct);

        Failures().Should().Equal(WiredTransactionFailureType.UserCantTrade);
        var failed = heard.OfType<WiredTransactionFailedEvent>().Single();
        failed.Reason.Should().Be(WiredTransactionFailureType.UserCantTrade);
        failed.PlayerId.Should().Be(_room.Avatars[USER].PlayerId);
        failed.SourceId.Value.Should().Be(CONTRACT);
        _room.Harness.Fakes.Log.Of(nameof(IWiredTradeGrain.StartContractAsync)).Should().BeEmpty();
        Notices().Should().BeEmpty();
    }

    /// <summary>
    /// action.47.B2 / trigger.26.B2: the user left the room (hotel view) with the payment window
    /// open, before and after Accept: WiredTradeCancelled 0 and Transaction Failed fired, the
    /// offered item kept (official client capture 2026-10-25T04-56-47 / 04-57-34, 2/2). Ours kept
    /// the trade open until it timed out.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Leaving_the_room_cancels_the_users_open_contract_transaction(bool open)
    {
        _room.Enter(USER, 1, 1);
        var playerId = _room.Avatars[USER].PlayerId;

        if (open)
            OpenTransaction(playerId);

        await _room.Harness.Room.RemoveAvatarFromPlayerAsync(
            ActionContext.CreateForPlayer(playerId, 1),
            playerId,
            Ct
        );

        _room
            .Harness.Fakes.Log.Of(nameof(IWiredTradeGrain.CancelAsync))
            .Select(x => x.Args[0])
            .Should()
            .Equal(open ? [WiredTransactionFailureType.UserCancelled] : []);
    }

    // action.47.R1 (nothing picked), R1b (a contract, no chest), B3 (a chest and a fresh reward
    // contract, which gives nothing): no WiredTransactionFail, no Transaction Failed, the bubble.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task An_initiate_transaction_that_cannot_start_tells_only_the_room(
        bool chestPicked,
        bool contractPicked
    )
    {
        AddChest(locked: false, coins: CHEST_COINS);
        _room.AddFloorItem(CONTRACT, 5, 5, "wired_contract_reward", createLogic: (factory, ctx) =>
            new FurnitureWiredRewardContractLogic(factory, ctx)
        );
        var box = await AddInitiateTransactionAsync(
            chestPicked ? [CHEST] : [],
            contractPicked ? [CONTRACT] : []
        );
        var heard = Listen();

        await box.ExecuteAsync(ExecutionContext(userSelected: true), Ct);

        _room.Harness.Fakes.Sent<WiredTransactionFailMessageComposer>().Should().BeEmpty();
        heard.OfType<WiredTransactionFailedEvent>().Should().BeEmpty();
        Notices().Should().Equal(TRANSACTION_FAILURE);
    }

    // action.47.B7 (2026-10-25T05-08-34 / 05-08-53, 1/1 + 1/1): a payment contract asking for
    // credits with only the furni chest picked tells the user 15 and no transaction starts; with
    // the credit chest picked too the view opened. Ours opened it with the furni chest alone.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_credit_contract_needs_a_credit_chest_among_the_picks(bool creditChest)
    {
        const int FURNI_CHEST = 33;

        AddChest(locked: false, coins: CHEST_COINS, furni: true, id: FURNI_CHEST);

        if (creditChest)
            AddChest(locked: false, coins: CHEST_COINS);

        var contract = _room.AddFloorItem(
            CONTRACT,
            5,
            5,
            "wired_contract_payment",
            createLogic: (factory, ctx) => new FurnitureWiredPaymentContractLogic(factory, ctx)
        );
        contract.ExtraData.UpdateSection(
            WiredContractData.SECTION,
            new WiredContractData
            {
                Contract = new()
                {
                    ContractId = CONTRACT,
                    Type = WiredContractType.Payment,
                    Definition = new()
                    {
                        YouGive =
                        [
                            new()
                            {
                                Nodes =
                                [
                                    new()
                                    {
                                        Type = TradeRequirementNodeType.Coin,
                                        Amount = 5,
                                        ItemType = null,
                                    },
                                ],
                            },
                        ],
                        YouGet = null,
                    },
                    PaymentMode = WiredContractPaymentMode.Specific,
                },
            }
        );
        var box = await AddInitiateTransactionAsync(
            creditChest ? [FURNI_CHEST, CHEST] : [FURNI_CHEST],
            [CONTRACT]
        );

        await box.ExecuteAsync(ExecutionContext(userSelected: true), Ct);

        Failures()
            .Should()
            .Equal(creditChest ? [] : [WiredTransactionFailureType.NoOrLockedChests]);
        _room
            .Harness.Fakes.Log.Of(nameof(IWiredTradeGrain.StartContractAsync))
            .Should()
            .HaveCount(creditChest ? 1 : 0);
    }

    // Official client capture 2026-12-25 (qlab-ctx67 and ctx68): 15 without a chest of each kind the
    // contract uses, in any of its options and on either side. Ours asked for a credit chest only
    // when every option needed one, and never for a furni chest.
    [Theory]
    [InlineData("a credit or a duck", true, "c|d", "", 15)]
    [InlineData("a duck or a credit", true, "d|c", "", 15)]
    [InlineData("a credit or a duck", false, "c|d", "", 15)]
    [InlineData("a credit and a duck", true, "cd", "", 15)]
    [InlineData("a duck", true, "d", "", 15)]
    [InlineData("a duck for a credit", true, "d", "c", 15)]
    [InlineData("a reward of a duck", true, "", "d", 15)]
    [InlineData("a reward of a credit", false, "", "c", 15)]
    [InlineData("a credit and a duck", null, "cd", "", 0)]
    public async Task A_contract_needs_a_chest_of_each_kind_it_uses(
        string what,
        bool? onlyCreditChest,
        string give,
        string get,
        int told
    )
    {
        const int FURNI_CHEST = 33;

        AddChest(locked: false, coins: CHEST_COINS);
        AddChest(locked: false, coins: 0, furni: true, id: FURNI_CHEST);

        var type =
            get.Length == 0 ? WiredContractType.Payment
            : give.Length == 0 ? WiredContractType.Reward
            : WiredContractType.Trade;
        var contract = _room.AddFloorItem(
            CONTRACT,
            5,
            5,
            "wired_contract",
            createLogic: (factory, ctx) =>
                type switch
                {
                    WiredContractType.Payment => new FurnitureWiredPaymentContractLogic(
                        factory,
                        ctx
                    ),
                    WiredContractType.Reward => new FurnitureWiredRewardContractLogic(factory, ctx),
                    _ => new FurnitureWiredTradeContractLogic(factory, ctx),
                }
        );
        contract.ExtraData.UpdateSection(
            WiredContractData.SECTION,
            new WiredContractData
            {
                Contract = new()
                {
                    ContractId = CONTRACT,
                    Type = type,
                    Definition = new()
                    {
                        YouGive = give.Length == 0 ? [] : [.. give.Split('|').Select(Elements)],
                        YouGet = get.Length == 0 ? null : Elements(get),
                    },
                    PaymentMode = WiredContractPaymentMode.Specific,
                },
            }
        );
        var box = await AddInitiateTransactionAsync(
            onlyCreditChest switch
            {
                true => [CHEST],
                false => [FURNI_CHEST],
                null => [CHEST, FURNI_CHEST],
            },
            [CONTRACT]
        );

        await box.ExecuteAsync(ExecutionContext(userSelected: true), Ct);

        Failures().Select(x => (int)x).Should().Equal(told == 0 ? [] : [told], what);
        _room
            .Harness.Fakes.Log.Of(nameof(IWiredTradeGrain.StartContractAsync))
            .Should()
            .HaveCount(told == 0 ? 1 : 0, what);

        static TradeRequirementRuleSnapshot Elements(string kinds) =>
            new()
            {
                Nodes =
                [
                    .. kinds.Select(kind => new TradeRequirementNodeSnapshot
                    {
                        Type =
                            kind == 'c'
                                ? TradeRequirementNodeType.Coin
                                : TradeRequirementNodeType.Furni,
                        Amount = 1,
                        ItemType =
                            kind == 'c'
                                ? null
                                : new()
                                {
                                    IsWallItem = false,
                                    TypeId = 179,
                                    LegacyPosterId = "",
                                },
                    }),
                ],
            };
    }

    // addon.20.E9 (1 of 1): the fresh defaults, both sides off, are refused.
    [Fact]
    public async Task A_custom_contract_with_both_sides_off_is_refused_as_misconfigured()
    {
        _room.AddBox<WiredAddonCustomContract>(BOX, 0, 0, "wf_xtra_custom_contract");

        var result = await _room.SaveWithResultAsync<UpdateAddonMessage>(
            BOX,
            intParams: [0, 0, 0, 1, -20, 0, 0, 0, 1, -20],
            variableIds: ["n", "n"]
        );

        result.IsSaved.Should().BeFalse();
        result.ErrorKey.Should().Be("wiredfurni.error.misconfigured_contract");
    }

    private void AddChest(bool locked, int coins, bool furni = false, int id = CHEST)
    {
        var chest = (FurnitureWiredChestLogic)
            _room
                .AddFloorItem(
                    id,
                    4,
                    furni ? 3 : 4,
                    furni ? "wired_chest_furni" : "wired_chest_coins",
                    createLogic: (factory, ctx) =>
                        furni
                            ? new FurnitureWiredFurniChestLogic(factory, ctx)
                            : new FurnitureWiredCoinsChestLogic(factory, ctx)
                )
                .Logic;

        chest
            .SetMapDataAsync(
                new Dictionary<string, string>
                {
                    [WiredChestData.IS_WIRED_ENABLED] = WiredChestData.TRUE,
                    [WiredChestData.LOCKED] = locked ? WiredChestData.TRUE : WiredChestData.FALSE,
                },
                refresh: false
            )
            .GetAwaiter()
            .GetResult();
        // Summary's setter is private to the chest base class.
        typeof(FurnitureWiredChestLogic)
            .GetProperty(nameof(FurnitureWiredChestLogic.Summary))!
            .SetValue(
                chest,
                WiredChestSummarySnapshot.Empty with
                {
                    Coins = coins,
                    MaxCapacity = 5000,
                }
            );
        _room.Harness.Fakes.Handlers[nameof(IWiredChestGrain.WithdrawAsync)] = call =>
        {
            var amount = ((WiredChestWithdrawRequest)call.Args[0]!).Amount;

            _withdrawn.Add(amount);

            return Task.FromResult(
                new WiredChestMoveResultSnapshot
                {
                    Failure = null,
                    TransactionId = 1,
                    Coins = amount ?? coins,
                    Items = [],
                    Summary = WiredChestSummarySnapshot.Empty,
                }
            );
        };
    }

    // The trade grain opens the window on a call the room does not wait for, so the user may be
    // gone by the time the room hears of it (inferred: Habbo opens it at once).
    [Fact]
    [Trait("evidence", "inferred")]
    public void A_trade_that_opens_after_its_user_left_is_cancelled()
    {
        OpenTransaction(playerId: 77);

        _room
            .Harness.Fakes.Log.Of(nameof(IWiredTradeGrain.CancelAsync))
            .Select(x => x.Args[0])
            .Should()
            .Equal(WiredTransactionFailureType.UserCancelled);
    }

    // The lines of a real room log (official client capture 2026-12-25): the monitor's error
    // first, then the reason, which is written every time.
    [Fact]
    public async Task The_room_log_names_each_transaction_failure_and_its_user()
    {
        _room.Enter(USER, 1, 1, name: "Ducky");
        var player = _room.Avatars[USER].PlayerId;
        var system = _room.Harness.Room.WiredTransactionSystem;

        system.TellFailure(player, WiredTransactionFailureType.Empty);
        await system.FailAsync(
            player,
            CONTRACT,
            WiredTransactionFailureType.FundsGone,
            notify: false,
            Ct
        );
        await system.FailAsync(
            player,
            CONTRACT,
            WiredTransactionFailureType.UserCancelled,
            notify: false,
            Ct
        );
        system.ReportNoContract();

        _room
            .Harness.Module<RoomWiredMonitorSystem>()
            .GetRoomLogs()
            .Select(x => x.Message)
            .Should()
            .Equal(
                "Wired error: TRANSACTION_FAILURE. (usage=0, users=1)",
                $"Transaction failure: EMPTY_TRANSACTION. (userId={player.Value}, userName=Ducky)",
                $"Transaction failure: FUNDS_NO_LONGER_AVAILABLE. (userId={player.Value}, userName=Ducky)",
                "Transaction failure: MISCONFIG_TOO_MANY_OR_NO_CONTRACTS. (userId=-1, userName=null)"
            );
    }

    /// <summary>The room has heard that this player's window is open, a contract's or a deposit.</summary>
    private void OpenTransaction(int playerId = 1, int? contractId = CONTRACT) =>
        _room.Harness.Room.WiredTransactionSystem.SetProgress(
            playerId,
            new WiredTransactionProgressSnapshot
            {
                StartedAtMs = 0,
                ContractId = contractId,
                State = WiredTransactionStateType.AddingItems,
                CanAccept = false,
                Multiplier = 0,
            }
        );

    private void AddReward(int coins)
    {
        var contract = _room.AddFloorItem(
            CONTRACT,
            5,
            5,
            "wired_contract_reward",
            createLogic: (factory, ctx) => new FurnitureWiredRewardContractLogic(factory, ctx)
        );

        contract.ExtraData.UpdateSection(
            WiredContractData.SECTION,
            new WiredContractData
            {
                Contract = new()
                {
                    ContractId = CONTRACT,
                    Type = WiredContractType.Reward,
                    Definition = new()
                    {
                        YouGive = [],
                        YouGet = new()
                        {
                            Nodes =
                            [
                                new()
                                {
                                    Type = TradeRequirementNodeType.Coin,
                                    Amount = coins,
                                    ItemType = null,
                                },
                            ],
                        },
                    },
                },
            }
        );
    }

    private async Task<WiredActionGiveCurrencyFromChest> AddGiveCurrencyAsync(
        int[] chests,
        int mode,
        int amount = 1
    )
    {
        var box = _room.AddBox<WiredActionGiveCurrencyFromChest>(BOX, 0, 0, "wf_act_give_currency");

        (
            await _room.SaveAsync<UpdateActionMessage>(
                BOX,
                intParams: [mode, amount, 0, -20, 1, 11],
                stuffIds: chests,
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                    [WiredFurniSourceType.SelectorItems],
                ],
                playerSources:
                [
                    [WiredPlayerSourceType.TriggeredUser],
                    [WiredPlayerSourceType.SelectorUsers],
                ],
                definitionSpecifics: [0],
                variableIds: ["n"]
            )
        )
            .Should()
            .BeTrue();

        return box;
    }

    private async Task<WiredActionInitiateTransaction> AddInitiateTransactionAsync(
        int[] chests,
        int[] contracts
    )
    {
        var box = _room.AddBox<WiredActionInitiateTransaction>(
            BOX,
            0,
            0,
            "wf_act_init_transaction"
        );

        (
            await _room.SaveAsync<UpdateActionMessage>(
                BOX,
                intParams: [0, 10, 0, -20, 0, 300],
                stuffIds: chests,
                stuffIds2: contracts,
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                    [WiredFurniSourceType.SecondaryItems],
                    [WiredFurniSourceType.SelectorItems],
                ],
                playerSources:
                [
                    [WiredPlayerSourceType.TriggeredUser],
                    [WiredPlayerSourceType.SelectorUsers],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();

        return box;
    }

    private WiredExecutionContext ExecutionContext(bool userSelected)
    {
        _room.Enter(USER, 1, 1);

        var ctx = new WiredExecutionContext(_room.Harness.Room) { CancellationToken = Ct };

        if (userSelected)
            ctx.Selected.SelectedAvatarIds.Add(USER);

        return ctx;
    }

    private WiredProcessingContext Context() =>
        new(_room.Harness.Room)
        {
            Event = new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                StackIds = [],
            },
            Stack = _room.Harness.Fakes.Create<IWiredStack>(),
        };

    private List<RoomEvent> Listen()
    {
        var heard = new HeardEvents();

        _room.Harness.Module<RoomEventModule>().Register(heard);

        return heard.Events;
    }

    private IEnumerable<WiredTransactionFailureType> Failures() =>
        _room.Harness.Fakes.Sent<WiredTransactionFailMessageComposer>().Select(x => x.FailureType);

    private IEnumerable<string> Notices() =>
        _room
            .Harness.Fakes.Sent<NotificationDialogMessageComposer>()
            .Select(x => x.Parameters["message"]);

    private sealed class HeardEvents : IRoomEventListener
    {
        public List<RoomEvent> Events { get; } = [];

        public Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct)
        {
            Events.Add(evt);

            return Task.CompletedTask;
        }
    }
}
