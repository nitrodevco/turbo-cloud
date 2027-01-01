using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using FluentAssertions;
using Orleans.Streams;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Vault.Enums;
using Turbo.Primitives.WiredTrading;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Grains;
using Turbo.Primitives.WiredTrading.Snapshots;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.WiredTrading;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredTrading;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Wired contracts: an offer is held to the contract's options the way the client counts it,
/// a contract keeps only what its editor allows, and a contract's trade window is opened once,
/// replaced only when wired cancelled it, and carried out only when its requirements are met.
/// </summary>
public class WiredContractTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const int CHAIR_SPRITE = 30;
    private const int LAMP_SPRITE = 31;
    private const int CONTRACT = 7;
    private const int PLAYER = 5;

    private static readonly ChestItemTypeSnapshot Chair = Type(CHAIR_SPRITE);
    private static readonly ChestItemTypeSnapshot Lamp = Type(LAMP_SPRITE);

    // What two options are met by adds up, in their order, and all of the offer has to be used
    // (official client capture 2026-12-25, qlab-ctx60 to ctx62). Ours counted the one option met
    // most often and left the rest in the offer.
    [Theory]
    // Two chairs or one lamp, up to three times.
    [InlineData(2, 1, 3, 2, 0, 1, true)]
    [InlineData(2, 1, 3, 2, 1, 2, true)]
    [InlineData(2, 1, 3, 1, 1, 1, false)]
    [InlineData(2, 1, 3, 4, 1, 3, true)]
    // Up to once: the chairs are the first option, and the lamp is left over.
    [InlineData(2, 1, 1, 2, 1, 1, false)]
    public void What_the_options_are_met_by_adds_up(
        int chairs,
        int lamps,
        int multiplier,
        int offeredChairs,
        int offeredLamps,
        int met,
        bool canAccept
    )
    {
        var request = Request(
            [Rule(Furni(Chair, chairs)), Rule(Furni(Lamp, lamps))],
            TradeRequirementRulesType.AutoMultiplier,
            multiplier
        );
        List<FurnitureItemSnapshot> offer =
        [
            .. Enumerable.Range(1, offeredChairs).Select(id => Item(id, CHAIR_SPRITE)),
            .. Enumerable.Range(50, offeredLamps).Select(id => Item(id, LAMP_SPRITE)),
        ];

        WiredContractOffers.TimesMet(request, offer).Should().Be(met);
        WiredContractOffers.CanAccept(request, offer).Should().Be(canAccept);
    }

    // Two chairs or five: five are two twice and one over, though the second option takes them
    // all.
    [Fact]
    public void The_options_are_taken_in_their_order_without_looking_for_a_better_split()
    {
        var request = Request(
            [Rule(Furni(Chair, 2)), Rule(Furni(Chair, 5))],
            TradeRequirementRulesType.AutoMultiplier,
            multiplier: 5
        );
        List<FurnitureItemSnapshot> offer =
        [
            .. Enumerable.Range(1, 5).Select(id => Item(id, CHAIR_SPRITE)),
        ];

        WiredContractOffers.TimesMet(request, offer).Should().Be(2);
        WiredContractOffers.CanAccept(request, offer).Should().BeFalse();
    }

    [Fact]
    public void Two_elements_of_one_type_are_needed_together()
    {
        var request = Request(
            [Rule(Furni(Chair, 2), Furni(Chair, 1))],
            TradeRequirementRulesType.Single,
            1
        );

        WiredContractOffers
            .CanAccept(request, [Item(1, CHAIR_SPRITE), Item(2, CHAIR_SPRITE)])
            .Should()
            .BeFalse();
        WiredContractOffers
            .CanAccept(
                request,
                [Item(1, CHAIR_SPRITE), Item(2, CHAIR_SPRITE), Item(3, CHAIR_SPRITE)]
            )
            .Should()
            .BeTrue();
    }

    [Fact]
    public void Only_what_some_option_asks_for_may_be_offered()
    {
        var request = Request([Rule(Furni(Chair, 1))], TradeRequirementRulesType.Single, 1);

        WiredContractOffers.CanOffer(request, Item(1, CHAIR_SPRITE)).Should().BeTrue();
        WiredContractOffers.CanOffer(request, Item(2, LAMP_SPRITE)).Should().BeFalse();
        // One too many credits, which is refused as that (the test below).
        WiredContractOffers.CanOffer(request, Item(3, 0, "CF_10_goldbar")).Should().BeTrue();
    }

    [Fact]
    public void A_multiplier_is_accepted_only_when_met_as_often_as_it_asks()
    {
        var request = Request([Rule(Furni(Chair, 1))], TradeRequirementRulesType.Multiplier, 3);

        List<FurnitureItemSnapshot> offer = [Item(1, CHAIR_SPRITE), Item(2, CHAIR_SPRITE)];

        WiredContractOffers.CanAccept(request, offer).Should().BeFalse();

        offer.Add(Item(3, CHAIR_SPRITE));

        WiredContractOffers.CanAccept(request, offer).Should().BeTrue();
    }

    [Fact]
    public void A_new_reward_contract_shows_its_popup_by_default()
    {
        // Habbo's editor on a fresh reward contract: "Show pop-up by default" ticked.
        CreateRoomWithContract(reward: true).Contract.Contract.ShowDialog.Should().BeTrue();
        CreateRoomWithContract().Contract.Contract.ShowDialog.Should().BeFalse();
    }

    [Fact]
    public async Task A_contract_with_more_options_than_the_editor_allows_is_not_saved()
    {
        var (room, contract) = CreateRoomWithContract();
        var tooMany = Contract([.. Enumerable.Repeat(Rule(Coins(1)), 4)]);

        var saved = await room.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(1, 1),
            CONTRACT,
            new UpdateContractInteraction { Contract = tooMany },
            Ct
        );

        saved.Should().BeFalse();
        contract.Contract.Definition.YouGive!.Value.Should().BeEmpty();
        room.Fakes.Sent<WiredContractUpdateResultMessageComposer>(SendRoute.Direct)
            .Should()
            .ContainSingle(x => !x.IsSuccess && x.FailCode == WiredContractFailCodes.INVALID_RULES);
    }

    [Fact]
    public async Task A_valid_contract_is_kept_as_saved()
    {
        var (room, contract) = CreateRoomWithContract();

        var saved = await room.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(1, 1),
            CONTRACT,
            new UpdateContractInteraction { Contract = Contract([Rule(Coins(25))]) },
            Ct
        );

        saved.Should().BeTrue();
        contract.Contract.Definition.YouGive!.Value.Single().Nodes.Single().Amount.Should().Be(25);
    }

    // Official client capture 2026-12-25 (qlab-ctx68): category 5 refused in a reward contract, with
    // the code below, and saved in a payment. Ours saved both.
    [Theory]
    [InlineData(true, "invalid_earning_category")]
    [InlineData(false, "")]
    public async Task Only_a_reward_is_refused_for_a_category_its_editor_does_not_offer(
        bool reward,
        string failCode
    )
    {
        var (room, _) = CreateRoomWithContract(reward);
        var contract = Contract([Rule(Coins(1))]) with { RewardCategory = 5 };

        if (reward)
            contract = contract with
            {
                Type = WiredContractType.Reward,
                Definition = new() { YouGive = null, YouGet = Rule(Coins(1)) },
            };

        var saved = await room.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(1, 1),
            CONTRACT,
            new UpdateContractInteraction { Contract = contract },
            Ct
        );

        saved.Should().Be(!reward);
        room.Fakes.Sent<WiredContractUpdateResultMessageComposer>(SendRoute.Direct)
            .Should()
            .ContainSingle(x => x.IsSuccess == !reward && x.FailCode == failCode);
    }

    // Habbo saved a contract for one bronze coin as furni and opened its window (official client
    // capture 2026-12-25, qlab-ctx64). Ours refused it.
    [Fact]
    public async Task A_contract_may_ask_for_credit_furni_as_furni()
    {
        var (room, contract) = CreateRoomWithContract();
        room.Fakes.Handlers[nameof(IFurnitureDefinitionProvider.TryGetDefinitionBySprite)] = _ =>
            Item(1, CHAIR_SPRITE, "CF_1_coin_bronze").Definition;

        var saved = await room.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(1, 1),
            CONTRACT,
            new UpdateContractInteraction { Contract = Contract([Rule(Furni(Chair, 1))]) },
            Ct
        );

        saved.Should().BeTrue();
        contract
            .Contract.Definition.YouGive!.Value.Single()
            .Nodes.Single()
            .ItemType.Should()
            .Be(Chair);
    }

    // The payment is all that was offered, whichever options it met.
    [Fact]
    public async Task A_confirmed_trade_takes_the_whole_offer()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        fakes.Handlers["GetItemSnapshotsAsync"] = _ =>
            Task.FromResult<ImmutableArray<FurnitureItemSnapshot>>([
                Item(1, CHAIR_SPRITE),
                Item(2, CHAIR_SPRITE),
                Item(3, LAMP_SPRITE),
            ]);
        fakes.Handlers["CompleteWiredContractTradeAsync"] = _ =>
            Task.FromResult<WiredTransactionFailureType?>(null);

        await trade.StartContractAsync(
            Request(
                [Rule(Furni(Chair, 2)), Rule(Furni(Lamp, 1))],
                TradeRequirementRulesType.AutoMultiplier,
                5
            ),
            Ct
        );
        await trade.AddItemsAsync([1, 2, 3], Ct);
        await trade.ConfirmAsync(false, Ct);
        await trade.ConfirmAsync(true, Ct);

        var completed = fakes.Log.Of("CompleteWiredContractTradeAsync").Single();
        ((ImmutableArray<FurnitureItemSnapshot>)completed.Args[2]!)
            .Select(x => x.ItemId.Value)
            .Should()
            .Equal(1, 2, 3);
        completed.Args[3].Should().Be(2, "the first option once and the second once");
        fakes
            .Sent<WiredTransactionSuccessMessageComposer>(SendRoute.Direct)
            .Should()
            .ContainSingle(x => x.Contents.Type == WiredTransactionSuccessType.Payment);
    }

    // Habbo takes the first press whatever is offered, and the second one cancels with 1 what
    // cannot go through. Ours did not hear the first press, and left the window open.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Accepting_what_does_not_do_cancels_the_trade_as_invalid(bool contract)
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        OfferAsAsked(fakes);

        if (contract)
        {
            await trade.StartContractAsync(
                Request([Rule(Furni(Chair, 2))], TradeRequirementRulesType.Single, 1),
                Ct
            );
            await trade.AddItemsAsync([1], Ct);
        }
        else
            await trade.StartChestDepositAsync(1, 100, WiredChestKind.Furni, 1000, Ct);

        await trade.ConfirmAsync(false, Ct);

        Reported(fakes).Last().State.Should().Be(WiredTransactionStateType.Confirmed);
        Reported(fakes).Last().CanAccept.Should().BeFalse();
        fakes.Sent<WiredTradeCancelledMessageComposer>(SendRoute.Direct).Should().BeEmpty();

        await trade.ConfirmAsync(true, Ct);

        fakes
            .Sent<WiredTradeCancelledMessageComposer>(SendRoute.Direct)
            .Select(x => x.FailureType)
            .Should()
            .Equal(WiredTransactionFailureType.Invalid);
        Failed(fakes).Should().Equal(contract ? [WiredTransactionFailureType.Invalid] : []);
        fakes.Log.Of("CompleteWiredContractTradeAsync").Should().BeEmpty();
        fakes.Log.Of("DepositIntoWiredChestAsync").Should().BeEmpty();
    }

    // Once accepted, neither another furni nor taking one back was answered, and the trade took
    // what was there. Ours took the acceptance back.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_accepted_offer_stays_as_it_is(bool contract)
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        OfferAsAsked(fakes);
        fakes.Handlers["CompleteWiredContractTradeAsync"] = _ =>
            Task.FromResult<WiredTransactionFailureType?>(null);
        fakes.Handlers["DepositIntoWiredChestAsync"] = _ => Task.FromResult(Moved(ChestHolding(1)));

        if (contract)
            await trade.StartContractAsync(
                Request([Rule(Furni(Chair, 1))], TradeRequirementRulesType.AutoMultiplier, 5),
                Ct
            );
        else
            await trade.StartChestDepositAsync(1, 100, WiredChestKind.Furni, 1000, Ct);

        await trade.AddItemsAsync([1], Ct);
        await trade.ConfirmAsync(false, Ct);
        var sent = fakes.Sent<object>(SendRoute.Direct).Count();

        await trade.AddItemsAsync([2], Ct);
        await trade.RemoveItemsAsync([1], Ct);

        fakes.Sent<object>(SendRoute.Direct).Should().HaveCount(sent);

        await trade.ConfirmAsync(true, Ct);

        fakes
            .Log.Of(contract ? "CompleteWiredContractTradeAsync" : "DepositIntoWiredChestAsync")
            .Single()
            .Args.OfType<System.Collections.ICollection>()
            .Single()
            .Count.Should()
            .Be(1);
    }

    [Fact]
    public async Task A_final_confirm_before_accepting_cancels_the_trade_as_invalid()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        fakes.Handlers["GetItemSnapshotsAsync"] = _ =>
            Task.FromResult<ImmutableArray<FurnitureItemSnapshot>>([Item(1, CHAIR_SPRITE)]);
        fakes.Handlers["CompleteWiredContractTradeAsync"] = _ =>
            Task.FromResult<WiredTransactionFailureType?>(null);

        await trade.StartContractAsync(
            Request([Rule(Furni(Chair, 1))], TradeRequirementRulesType.Single, 1),
            Ct
        );
        await trade.AddItemsAsync([1], Ct);

        await trade.ConfirmAsync(true, Ct);

        fakes
            .Sent<WiredTradeCancelledMessageComposer>(SendRoute.Direct)
            .Should()
            .ContainSingle(x => x.FailureType == WiredTransactionFailureType.Invalid);
        fakes
            .Log.Of("ReportWiredTransactionFailedAsync")
            .Should()
            .ContainSingle(x =>
                (WiredTransactionFailureType)x.Args[2]! == WiredTransactionFailureType.Invalid
            );

        // The trade is over: accepting and confirming now moves nothing.
        await trade.ConfirmAsync(false, Ct);
        await trade.ConfirmAsync(true, Ct);
        fakes.Log.Of("CompleteWiredContractTradeAsync").Should().BeEmpty();
    }

    [Fact]
    public async Task The_room_hears_where_a_contract_trade_is_until_it_ends()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        var offered = new Queue<int>([1, 2]);
        fakes.Handlers["GetItemSnapshotsAsync"] = _ =>
            Task.FromResult<ImmutableArray<FurnitureItemSnapshot>>([
                Item(offered.Dequeue(), CHAIR_SPRITE),
            ]);
        fakes.Handlers["CompleteWiredContractTradeAsync"] = _ =>
            Task.FromResult<WiredTransactionFailureType?>(null);

        await trade.StartContractAsync(
            Request([Rule(Furni(Chair, 2))], TradeRequirementRulesType.Single, 1),
            Ct
        );
        await trade.AddItemsAsync([1], Ct);
        await trade.AddItemsAsync([2], Ct);
        await trade.ConfirmAsync(false, Ct);
        await trade.ConfirmAsync(true, Ct);

        var reported = fakes
            .Log.Of("ReportWiredTransactionProgressAsync")
            .Select(x => (WiredTransactionProgressSnapshot?)x.Args[1])
            .ToList();

        reported
            .Select(x =>
                x is null
                    ? "ended"
                    : $"{x.ContractId?.Value} {x.State} {x.CanAccept} {x.Multiplier}"
            )
            .Should()
            .Equal(
                $"{CONTRACT} AddingItems False 0",
                $"{CONTRACT} AddingItems False 0",
                $"{CONTRACT} AddingItems True 1",
                $"{CONTRACT} Confirmed True 1",
                "ended"
            );
        reported[0]!.StartedAtMs.Should().BeGreaterThan(0);
        reported
            .Take(4)
            .Select(x => x!.StartedAtMs)
            .Distinct()
            .Should()
            .ContainSingle("the trade keeps the time it opened");
    }

    [Fact]
    public async Task A_second_contract_is_refused_while_the_player_is_trading()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        var request = Request([Rule(Coins(10))], TradeRequirementRulesType.Single, 1);

        await trade.StartContractAsync(request, Ct);
        await trade.StartContractAsync(request, Ct);

        fakes.Sent<WiredTradeInitiateMessageComposer>(SendRoute.Direct).Should().ContainSingle();
        fakes
            .Log.Of("ReportWiredTransactionFailedAsync")
            .Should()
            .ContainSingle(x =>
                (WiredTransactionFailureType)x.Args[2]!
                == WiredTransactionFailureType.AlreadyTrading
            );
    }

    // The trade is memory only and nothing calls the grain while the window is open; Orleans
    // collects an idle activation while its player stays online, which forgot the trade and left
    // the window open on offers that went nowhere.
    [Fact]
    public async Task An_open_deposit_keeps_the_trade_grain_loaded_past_each_action()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        fakes.Handlers["GetItemSnapshotsAsync"] = _ =>
            Task.FromResult<ImmutableArray<FurnitureItemSnapshot>>([Item(1, CHAIR_SPRITE)]);

        await trade.StartChestDepositAsync(1, 100, WiredChestKind.Furni, 1000, Ct);
        await trade.AddItemsAsync([1], Ct);

        Pins(fakes)
            .Should()
            .Equal(
                // WiredChestConfig.TradeKeepAliveMinutes as shipped, from each action.
                [TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(30)],
                "idle collection would forget the open trade"
            );
    }

    [Fact]
    public async Task A_contract_keeps_the_trade_grain_loaded_until_it_times_out()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        var hours = (int)TimeSpan.FromHours(2).TotalSeconds;

        await trade.StartContractAsync(
            Request([Rule(Coins(10))], TradeRequirementRulesType.Single, 1) with
            {
                TimeoutSeconds = hours,
            },
            Ct
        );

        Pins(fakes)
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeGreaterThan(TimeSpan.FromSeconds(hours), "its own timer ends it");
    }

    private static IEnumerable<TimeSpan> Pins(Fakes fakes) =>
        fakes.Log.Of("DelayDeactivation").Select(call => (TimeSpan)call.Args[1]!);

    [Fact]
    public async Task A_trade_wired_cancelled_is_replaced_without_closing_the_window()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        var request = Request([Rule(Coins(10))], TradeRequirementRulesType.Single, 1);

        await trade.StartContractAsync(request, Ct);
        await trade.CancelByWiredAsync([], Ct);
        await trade.StartContractAsync(request, Ct);

        fakes.Sent<WiredTradeCancelledMessageComposer>(SendRoute.Direct).Should().BeEmpty();
        fakes
            .Sent<WiredTradeInitiateMessageComposer>(SendRoute.Direct)
            .Select(x => x.OverridePreviousTrade)
            .Should()
            .Equal(false, true);
        fakes
            .Log.Of("ReportWiredTransactionFailedAsync")
            .Should()
            .ContainSingle(x =>
                (WiredTransactionFailureType)x.Args[2]!
                == WiredTransactionFailureType.TradeCancelled
            );
    }

    // The trades below are official client captures of 2026-12-25 (qlab-ctx56 to ctx59).

    // The second side lists the furni the user would get, from the start; a trade has no layout,
    // and each multiplier is 1 in the other's mode. Ours sent an empty side and "generic".
    [Theory]
    [InlineData(TradeRequirementRulesType.Single, 1, 2, 1, 1)]
    [InlineData(TradeRequirementRulesType.Multiplier, 2, 4, 2, 1)]
    [InlineData(TradeRequirementRulesType.AutoMultiplier, 3, 0, 1, 3)]
    public async Task A_trade_opens_showing_the_furni_set_aside_for_the_user(
        TradeRequirementRulesType mode,
        int multiplier,
        int shown,
        int sentMultiplier,
        int sentAutoMaximum
    )
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        HoldFrom(fakes, stored: 10);

        await trade.StartContractAsync(TradeOneForTwo(mode, multiplier), Ct);

        var requirement = fakes
            .Sent<WiredTradeInitiateMessageComposer>(SendRoute.Direct)
            .Single()
            .Requirement;
        requirement.LayoutType.Should().BeEmpty();
        requirement.Rules!.Multiplier.Should().Be(sentMultiplier);
        requirement.Rules.AutoMultiplierMax.Should().Be(sentAutoMaximum);

        var items = LastItems(fakes);
        items.SecondItems.Should().HaveCount(shown);
        items.CanAccept.Should().BeFalse();
        items.Extra.Should().Be(0);
    }

    // Two asked for, one held: the window opened and closed at once with 6, and the triggers
    // heard 6. Ours opened it and failed at the confirm with 7.
    [Fact]
    public async Task A_trade_the_chests_cannot_reward_closes_at_once_with_6()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        HoldFrom(fakes, stored: 1);

        await trade.StartContractAsync(TradeOneForTwo(TradeRequirementRulesType.Single, 1), Ct);

        fakes.Sent<WiredTradeInitiateMessageComposer>(SendRoute.Direct).Should().ContainSingle();
        fakes
            .Sent<WiredTradeCancelledMessageComposer>(SendRoute.Direct)
            .Select(x => x.FailureType)
            .Should()
            .Equal(WiredTransactionFailureType.InsufficientFunds);
        fakes.Sent<WiredTradeItemsUpdateMessageComposer>(SendRoute.Direct).Should().BeEmpty();
        Failed(fakes).Should().Equal(WiredTransactionFailureType.InsufficientFunds);
        fakes.Log.Of("ReportWiredTransactionProgressAsync").Should().BeEmpty();
        fakes.Log.Of(nameof(IWiredChestGrain.ReleaseHoldAsync)).Should().ContainSingle();
    }

    // Three offered where two were asked for: error 4, then the window with the two. What adds
    // nothing is answered with its error alone.
    [Fact]
    public async Task Only_what_the_contract_still_needs_is_taken_into_the_offer()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        OfferAsAsked(fakes);

        await trade.StartContractAsync(
            Request([Rule(Furni(Chair, 2))], TradeRequirementRulesType.Single, 1),
            Ct
        );
        await trade.AddItemsAsync([1, 2, 3], Ct);

        Errors(fakes).Should().Equal(WiredTradeErrorType.RequirementsAlreadyMet);
        var items = LastItems(fakes);
        items.FirstItems.Select(x => x.ItemId.Value).Should().Equal(1, 2);
        items.CanAccept.Should().BeTrue();

        var updates = fakes.Sent<WiredTradeItemsUpdateMessageComposer>(SendRoute.Direct).Count();
        await trade.AddItemsAsync([3], Ct);
        await trade.RemoveItemsAsync([3], Ct);

        Errors(fakes)
            .Should()
            .Equal(
                WiredTradeErrorType.RequirementsAlreadyMet,
                WiredTradeErrorType.RequirementsAlreadyMet
            );
        fakes
            .Sent<WiredTradeItemsUpdateMessageComposer>(SendRoute.Direct)
            .Should()
            .HaveCount(updates, "the offer did not change");
    }

    // Two chairs and a lamp asked for: a third chair is more than any option takes while the
    // requirements are not met yet, which is 5, not 4.
    [Fact]
    public async Task More_of_a_type_than_an_option_takes_is_refused_with_its_own_error()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        OfferAsAsked(fakes);

        await trade.StartContractAsync(
            Request([Rule(Furni(Chair, 2), Furni(Lamp, 1))], TradeRequirementRulesType.Single, 1),
            Ct
        );
        await trade.AddItemsAsync([1, 2, 3], Ct);

        Errors(fakes).Should().Equal(WiredTradeErrorType.ExceedsOfferRequirements);
        LastItems(fakes).FirstItems.Should().HaveCount(2);
    }

    // Official client capture 2026-12-25 (qlab-ctx69 and ctx70): a bronze coin counts as a credit
    // and nothing else, so a payment of a duck, or of a bronze coin as furni, answered 5 to one,
    // and 4 once the duck was in. Ours called it an invalid item, 0.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_coin_a_contract_asks_no_credits_for_is_one_credit_too_many(
        bool askedAsFurni
    )
    {
        const int COIN_SPRITE = 2064;
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        fakes.Handlers["GetItemSnapshotsAsync"] = call =>
            Task.FromResult(
                ((ImmutableArray<RoomObjectId>)call.Args[0]!)
                    .Select(id =>
                        id == 1 ? Item(1, CHAIR_SPRITE) : Item(2, COIN_SPRITE, "CF_1_coin_bronze")
                    )
                    .ToImmutableArray()
            );
        var asked = askedAsFurni
            ? new ChestItemTypeSnapshot
            {
                IsWallItem = false,
                TypeId = COIN_SPRITE,
                LegacyPosterId = "",
            }
            : Chair;

        await trade.StartContractAsync(
            Request([Rule(Furni(asked, 1))], TradeRequirementRulesType.Single, 1),
            Ct
        );
        await trade.AddItemsAsync([2], Ct);

        Errors(fakes).Should().Equal(WiredTradeErrorType.ExceedsOfferRequirements);

        if (askedAsFurni)
            return;

        await trade.AddItemsAsync([1], Ct);
        await trade.AddItemsAsync([2], Ct);

        Errors(fakes)
            .Should()
            .Equal(
                WiredTradeErrorType.ExceedsOfferRequirements,
                WiredTradeErrorType.RequirementsAlreadyMet
            );
    }

    // One for two, up to five times, out of a chest of three: the second furni stays in the
    // offer with error 6, the reward shown stays at what the chest covers, and it cannot be
    // accepted until one is taken back.
    [Fact]
    public async Task An_auto_multiplier_the_chests_cannot_follow_cannot_be_accepted()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        OfferAsAsked(fakes);
        HoldFrom(fakes, stored: 3);
        fakes.Handlers["CompleteWiredContractTradeAsync"] = _ =>
            Task.FromResult<WiredTransactionFailureType?>(null);

        await trade.StartContractAsync(
            TradeOneForTwo(TradeRequirementRulesType.AutoMultiplier, 5),
            Ct
        );
        await trade.AddItemsAsync([1], Ct);
        LastItems(fakes).CanAccept.Should().BeTrue();
        await trade.AddItemsAsync([2], Ct);

        fakes
            .Sent<WiredTradeTransactionNotificationMessageComposer>(SendRoute.Direct)
            .Select(x => x.Error)
            .Should()
            .Equal(WiredTradeErrorType.OutOfFunds);
        var items = LastItems(fakes);
        items.FirstItems.Should().HaveCount(2);
        items.SecondItems.Should().HaveCount(2);
        items.CanAccept.Should().BeFalse();
        items.Extra.Should().Be(2);

        await trade.RemoveItemsAsync([2], Ct);
        LastItems(fakes).CanAccept.Should().BeTrue();

        await trade.AddItemsAsync([2], Ct);
        await trade.ConfirmAsync(false, Ct);
        await trade.ConfirmAsync(true, Ct);
        fakes.Log.Of("CompleteWiredContractTradeAsync").Should().BeEmpty();
        Failed(fakes).Should().Equal(WiredTransactionFailureType.Invalid);
    }

    // Asked for with a payment open, and with a deposit open: 4, and the open one stays. Ours
    // replaced it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_deposit_is_refused_while_the_player_is_trading(bool contractOpen)
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);

        if (contractOpen)
            await trade.StartContractAsync(
                Request([Rule(Coins(10))], TradeRequirementRulesType.Single, 1),
                Ct
            );
        else
            await trade.StartChestDepositAsync(1, 100, WiredChestKind.Furni, 1000, Ct);

        await trade.StartChestDepositAsync(1, 100, WiredChestKind.Furni, 1000, Ct);

        fakes.Sent<WiredTradeInitiateMessageComposer>(SendRoute.Direct).Should().ContainSingle();
        fakes
            .Sent<WiredTransactionFailMessageComposer>(SendRoute.Direct)
            .Select(x => x.FailureType)
            .Should()
            .Equal(WiredTransactionFailureType.AlreadyTrading);
        Failed(fakes).Should().BeEmpty("no transaction of a contract failed");
    }

    // The deposit counts nothing as met, and the client hears of the success before the window
    // closes.
    [Fact]
    public async Task A_deposit_meets_nothing_and_tells_the_success_before_it_closes()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        OfferAsAsked(fakes);
        fakes.Handlers["DepositIntoWiredChestAsync"] = _ => Task.FromResult(Moved(ChestHolding(1)));

        await trade.StartChestDepositAsync(1, 100, WiredChestKind.Furni, 1000, Ct);
        await trade.AddItemsAsync([1], Ct);

        LastItems(fakes).Extra.Should().Be(0);
        LastItems(fakes).CanAccept.Should().BeTrue();

        await trade.ConfirmAsync(false, Ct);
        await trade.ConfirmAsync(true, Ct);

        fakes
            .Sent<object>(SendRoute.Direct)
            .Where(x =>
                x is WiredTransactionSuccessMessageComposer or WiredTradeCompletedMessageComposer
            )
            .Select(x => x.GetType())
            .Should()
            .Equal(
                typeof(WiredTransactionSuccessMessageComposer),
                typeof(WiredTradeCompletedMessageComposer)
            );

        // Its @transaction.* variables are held as a contract's are, without a contract.
        Reported(fakes)
            .Select(x => (x.ContractId, x.State, x.CanAccept, x.Multiplier))
            .Should()
            .Equal(
                (null, WiredTransactionStateType.AddingItems, false, 0),
                (null, WiredTransactionStateType.AddingItems, true, 0),
                (null, WiredTransactionStateType.Confirmed, true, 0)
            );
        fakes
            .Log.Of("ReportWiredTransactionProgressAsync")
            .Last()
            .Args[1]
            .Should()
            .BeNull("the trade ended");
    }

    // A donation to a furni chest asks for "any furni", met 0 times; that it takes no credit
    // furni follows from the type (inferred).
    [Fact]
    public async Task A_donation_asks_for_what_its_chests_take_and_meets_nothing()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        fakes.Handlers["GetItemSnapshotsAsync"] = _ =>
            Task.FromResult<ImmutableArray<FurnitureItemSnapshot>>([
                Item(1, CHAIR_SPRITE),
                Item(2, LAMP_SPRITE, "CF_10_goldbar"),
            ]);
        var request = Request([], TradeRequirementRulesType.Single, 1);

        await trade.StartContractAsync(
            request with
            {
                Contract = request.Contract with
                {
                    PaymentMode = WiredContractPaymentMode.Donation,
                },
                DonationType = TradeRequirementType.AnyFurni,
            },
            Ct
        );
        await trade.AddItemsAsync([1, 2], Ct);

        var requirement = fakes
            .Sent<WiredTradeInitiateMessageComposer>(SendRoute.Direct)
            .Single()
            .Requirement;
        requirement.Type.Should().Be(TradeRequirementType.AnyFurni);
        requirement.LayoutType.Should().Be("generic");
        requirement.Rules.Should().BeNull();
        var items = LastItems(fakes);
        items.FirstItems.Select(x => x.ItemId.Value).Should().Equal(1);
        items.CanAccept.Should().BeTrue();
        items.Extra.Should().Be(0);
    }

    // Cancel Transaction ends the trade as it runs; only an Initiate on the same stack still
    // finds it. Ours carried a confirm out in between.
    [Fact]
    public async Task A_trade_wired_cancelled_cannot_be_confirmed_any_more()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        OfferAsAsked(fakes);

        await trade.StartContractAsync(
            Request([Rule(Furni(Chair, 1))], TradeRequirementRulesType.Single, 1),
            Ct
        );
        await trade.AddItemsAsync([1], Ct);
        await trade.ConfirmAsync(false, Ct);
        await trade.CancelByWiredAsync([], Ct);
        await trade.ConfirmAsync(true, Ct);

        fakes.Log.Of("CompleteWiredContractTradeAsync").Should().BeEmpty();
    }

    // Which reasons counted as a transaction failure in the room, whose bubble shows them.
    [Theory]
    [InlineData(WiredTransactionFailureType.UserCancelled, false)]
    [InlineData(WiredTransactionFailureType.Timeout, false)]
    [InlineData(WiredTransactionFailureType.TradeCancelled, false)]
    [InlineData(WiredTransactionFailureType.AlreadyTrading, false)]
    [InlineData(WiredTransactionFailureType.InsufficientFunds, true)]
    [InlineData(WiredTransactionFailureType.FundsGone, true)]
    [InlineData(WiredTransactionFailureType.NoOrLockedChests, true)]
    public async Task The_room_counts_the_failures_its_chests_are_to_blame_for(
        WiredTransactionFailureType reason,
        bool counted
    )
    {
        var (room, _) = CreateRoomWithContract();

        await room.Room.ReportWiredTransactionFailedAsync(PLAYER, CONTRACT, reason, Ct);

        room.Fakes.Sent<NotificationDialogMessageComposer>()
            .Select(x => x.Parameters["message"])
            .Should()
            .Equal(counted ? ["${room.error.wired.transaction_failure}"] : []);
    }

    /// <summary>One chair for two lamps.</summary>
    private static WiredContractTradeRequest TradeOneForTwo(
        TradeRequirementRulesType rulesType,
        int multiplier
    )
    {
        var request = Request([Rule(Furni(Chair, 1))], rulesType, multiplier);

        return request with
        {
            Contract = request.Contract with
            {
                Type = WiredContractType.Trade,
                Definition = request.Contract.Definition with { YouGet = Rule(Furni(Lamp, 2)) },
            },
        };
    }

    /// <summary>The chest sets aside lamps, as many as it has.</summary>
    private static void HoldFrom(Fakes fakes, int stored) =>
        fakes.Handlers[nameof(IWiredChestGrain.HoldAsync)] = call =>
        {
            var nodes = ((TradeRequirementRuleSnapshot)call.Args[1]!).Nodes;
            var wanted = nodes.Sum(x => x.Amount);

            return Task.FromResult(
                new WiredChestHoldSnapshot
                {
                    Items =
                    [
                        .. Enumerable
                            .Range(50, Math.Min(wanted, stored))
                            .Select(id => Item(id, LAMP_SPRITE)),
                    ],
                    Coins = 0,
                    Missing = new()
                    {
                        Nodes = wanted > stored ? [nodes[0] with { Amount = wanted - stored }] : [],
                    },
                }
            );
        };

    /// <summary>The inventory has every chair the player offers.</summary>
    private static void OfferAsAsked(Fakes fakes) =>
        fakes.Handlers["GetItemSnapshotsAsync"] = call =>
            Task.FromResult<ImmutableArray<FurnitureItemSnapshot>>([
                .. ((ImmutableArray<RoomObjectId>)call.Args[0]!).Select(id =>
                    Item(id.Value, CHAIR_SPRITE)
                ),
            ]);

    private static WiredTradeItemsUpdateMessageComposer LastItems(Fakes fakes) =>
        fakes.Sent<WiredTradeItemsUpdateMessageComposer>(SendRoute.Direct).Last();

    private static IEnumerable<WiredTradeErrorType> Errors(Fakes fakes) =>
        fakes
            .Sent<WiredTradeTransactionNotificationMessageComposer>(SendRoute.Direct)
            .Select(x => x.Error);

    /// <summary>Where the room heard the trade was, without its end.</summary>
    private static IEnumerable<WiredTransactionProgressSnapshot> Reported(Fakes fakes) =>
        fakes
            .Log.Of("ReportWiredTransactionProgressAsync")
            .Select(x => x.Args[1])
            .OfType<WiredTransactionProgressSnapshot>();

    private static IEnumerable<object?> Failed(Fakes fakes) =>
        fakes.Log.Of("ReportWiredTransactionFailedAsync").Select(x => x.Args[2]);

    [Fact]
    public async Task A_reward_is_paid_out_of_the_chests_times_over_and_shown()
    {
        var (room, _) = CreateRoomWithContract();
        var chestItem = room.CreateFloorItem(
            100,
            3,
            3,
            Altitude.Zero,
            name: "wf_storage_coins1",
            logic: "wired_chest_coins",
            createLogic: (stuffDataFactory, ctx) =>
                new FurnitureWiredCoinsChestLogic(stuffDataFactory, ctx)
        );
        room.AddToRoom(chestItem);
        var chest = (FurnitureWiredChestLogic)chestItem.Logic;
        await chest.SetMapDataAsync(
            new Dictionary<string, string>
            {
                [WiredChestData.IS_WIRED_ENABLED] = WiredChestData.TRUE,
                [WiredChestData.LOCKED] = WiredChestData.FALSE,
            },
            refresh: false
        );
        typeof(FurnitureWiredChestLogic)
            .GetProperty(nameof(FurnitureWiredChestLogic.Summary))!
            .SetValue(chest, WiredChestSummarySnapshot.Empty with { Coins = 50 });
        room.Fakes.Handlers[nameof(IWiredChestGrain.WithdrawAsync)] = call =>
            Task.FromResult(
                new WiredChestMoveResultSnapshot
                {
                    Failure = null,
                    TransactionId = 1,
                    Coins = ((WiredChestWithdrawRequest)call.Args[0]!).Amount!.Value,
                    Items = [],
                    Summary = WiredChestSummarySnapshot.Empty,
                }
            );
        var player = room.Fakes.Create<Turbo.Primitives.Rooms.Object.Avatars.IRoomPlayer>(PLAYER);
        room.Fakes.Handlers["get_PlayerId"] = call =>
            call.Key is PLAYER ? (PlayerId)PLAYER : Fakes.NotHandled;
        room.Fakes.Handlers["get_Name"] = call => call.Key is PLAYER ? "player" : Fakes.NotHandled;
        var reward = new WiredContractSnapshot
        {
            ContractId = CONTRACT,
            Type = WiredContractType.Reward,
            Definition = new() { YouGive = [], YouGet = Rule(Coins(5)) },
            RewardText = "well done",
        };

        var heard = new HeardEvents();
        room.Module<RoomEventModule>().Register(heard);

        WiredTransactionFailureType? failure = WiredTransactionFailureType.InternalError;

        // The room does not wait for the player to be shown it: Transaction Completed fires.
        await room.Fakes.WithoutAnswersToSendsAsync(async () =>
            failure = await room.Room.WiredTransactionSystem.RewardAsync(
                player,
                [chest],
                reward,
                CONTRACT,
                times: 2,
                Ct
            )
        );

        failure.Should().BeNull();
        // What the @event.transaction_complete.* variables read: twice over, 10 credits out.
        heard
            .Events.OfType<WiredTransactionCompletedEvent>()
            .Single()
            .Should()
            .BeEquivalentTo(
                new
                {
                    Multiplier = 2,
                    DepositFurniCount = 0,
                    DepositCoinsCount = 0,
                    WithdrawalFurniCount = 0,
                    WithdrawalCoinsCount = 10,
                }
            );
        (
            (WiredChestWithdrawRequest)
                room.Fakes.Log.Of(nameof(IWiredChestGrain.WithdrawAsync)).Single().Args[0]!
        )
            .Amount.Should()
            .Be(10);
        var shown = room
            .Fakes.Sent<WiredTransactionSuccessMessageComposer>(SendRoute.Direct)
            .Single();
        shown.Contents.Type.Should().Be(WiredTransactionSuccessType.Rewarded);
        shown.Contents.RewardContents!.Nodes.Single().Amount.Should().Be(10);
        shown.Contents.RewardText.Should().Be("well done");
    }

    /// <summary>
    /// W7 lab action.47.B6 / trigger.25.B1 (2/2): a payment of one item into a furni chest set
    /// to capacity 0 completed (Success, Transaction Completed fired), then the chest passed the
    /// item to its owner's inventory with the <c>wired_chests.earnings</c> dialog (official
    /// client capture 2026-10-25, wlab10-full-20261025-044342). Ours refused it as chest full.
    /// What it already held counts (B6b-B6d, wlab13-full-20261025-092024, 4/4): holding 2 at
    /// capacity 1, the owner got 2 back; holding 1 at capacity 0, 2; exactly full, the paid one.
    /// Ours gave back only what the payment put past the capacity.
    /// </summary>
    [Theory]
    [InlineData("action.47.B6", 0, 0, 1)]
    [InlineData("action.47.B6b", 2, 1, 2)]
    [InlineData("action.47.B6c", 1, 1, 1)]
    [InlineData("action.47.B6d", 1, 0, 2)]
    public async Task A_payment_into_a_full_furni_chest_completes_and_the_overflow_goes_to_the_owner(
        string caseId,
        int held,
        int capacity,
        int givenBack
    )
    {
        const int OWNER = 1;
        var (room, _) = CreateRoomWithContract();
        var chestItem = room.CreateFloorItem(
            100,
            3,
            3,
            Altitude.Zero,
            name: "wf_storage_furni1",
            logic: "wired_chest_furni",
            createLogic: (stuffDataFactory, ctx) =>
                new FurnitureWiredFurniChestLogic(stuffDataFactory, ctx)
        );
        room.AddToRoom(chestItem);
        var chest = (FurnitureWiredChestLogic)chestItem.Logic;
        await chest.SetMapDataAsync(
            new Dictionary<string, string>
            {
                [WiredChestData.IS_WIRED_ENABLED] = WiredChestData.TRUE,
                [WiredChestData.LOCKED] = WiredChestData.FALSE,
                [WiredChestData.CAPACITY] = capacity.ToString(),
            },
            refresh: false
        );
        typeof(FurnitureWiredChestLogic)
            .GetProperty(nameof(FurnitureWiredChestLogic.Summary))!
            .SetValue(chest, ChestHolding(held));
        room.Fakes.Handlers[nameof(IWiredChestGrain.DepositAsync)] = _ =>
            Task.FromResult(Moved(ChestHolding(held + 1)));
        room.Fakes.Handlers[nameof(IWiredChestGrain.WithdrawAsync)] = _ =>
            Task.FromResult(Moved(ChestHolding(capacity)));
        var player = room.Fakes.Create<Turbo.Primitives.Rooms.Object.Avatars.IRoomPlayer>(PLAYER);
        room.Fakes.Handlers["get_PlayerId"] = call =>
            call.Key is PLAYER ? (PlayerId)PLAYER : Fakes.NotHandled;
        room.Fakes.Handlers["get_Name"] = call => call.Key is PLAYER ? "player" : Fakes.NotHandled;
        room.State.AvatarsByPlayerId[PLAYER] = PLAYER;
        room.State.AvatarsByObjectId[PLAYER] = player;
        var heard = new HeardEvents();
        room.Module<RoomEventModule>().Register(heard);

        var failure = await room.Room.WiredTransactionSystem.CompleteTradeAsync(
            ActionContext.CreateForPlayer(PLAYER, 1),
            Request([Rule(Furni(Chair, 1))], TradeRequirementRulesType.Single, 1),
            [Item(99, CHAIR_SPRITE)],
            times: 1,
            Ct
        );

        failure.Should().BeNull();
        heard.Events.OfType<WiredTransactionCompletedEvent>().Should().ContainSingle();
        heard.Events.OfType<WiredTransactionFailedEvent>().Should().BeEmpty();
        var withdrawal = (WiredChestWithdrawRequest)
            room.Fakes.Log.Of(nameof(IWiredChestGrain.WithdrawAsync)).Single().Args[0]!;
        withdrawal.ReceiverId.Should().Be((PlayerId)OWNER, caseId);
        withdrawal.Amount.Should().Be(givenBack, caseId);
        withdrawal.Order.Should().Be(WiredChestIterationMode.LastInFirstOut, caseId);
        room.Fakes.Log.Of("SendPersistentAsync")
            .Select(x => (x.Args[0], x.Args[1]))
            .Should()
            .Equal(((PlayerId)OWNER, "wired_chests.earnings"));
    }

    // Official client capture 2026-12-25: two credits paid into a chest holding 1 at capacity 1
    // left 1 in it and 2 in its owner's earnings under Wired chests (qlab-ctx69), and one paid at
    // capacity 0 did the same (ctx70). Ours refused the trade with 11 at the last confirm.
    [Theory]
    [InlineData(1, 1, 2, 2)]
    [InlineData(0, 0, 1, 1)]
    public async Task Credits_paid_into_a_full_chest_complete_and_the_overflow_waits_in_the_owners_earnings(
        int held,
        int capacity,
        int paid,
        int passedOn
    )
    {
        const int OWNER = 1;
        var (room, _) = CreateRoomWithContract();
        var chest = await AddChestAsync(room, COIN_CHEST, coins: true);
        await chest.SetMapDataAsync(
            new Dictionary<string, string> { [WiredChestData.CAPACITY] = capacity.ToString() },
            refresh: false
        );
        typeof(FurnitureWiredChestLogic)
            .GetProperty(nameof(FurnitureWiredChestLogic.Summary))!
            .SetValue(chest, CreditsHeld(held));
        EnterPlayer(room);
        room.Fakes.Handlers[nameof(IWiredChestGrain.DepositAsync)] = _ =>
            Task.FromResult(Moved(CreditsHeld(held + paid)));
        room.Fakes.Handlers[nameof(IWiredChestGrain.WithdrawAsync)] = _ =>
            Task.FromResult(Moved(CreditsHeld(capacity)));
        var heard = new HeardEvents();
        room.Module<RoomEventModule>().Register(heard);

        var failure = await room.Room.WiredTransactionSystem.CompleteTradeAsync(
            ActionContext.CreateForPlayer(PLAYER, 1),
            Request([Rule(Coins(paid))], TradeRequirementRulesType.Single, 1) with
            {
                ChestIds = [COIN_CHEST],
            },
            [.. Enumerable.Range(0, paid).Select(i => Item(90 + i, 2064, "CF_1_coin_bronze"))],
            times: 1,
            Ct
        );

        failure.Should().BeNull();
        heard.Events.OfType<WiredTransactionCompletedEvent>().Should().ContainSingle();
        var overflow = (WiredChestWithdrawRequest)
            room.Fakes.Log.Of(nameof(IWiredChestGrain.WithdrawAsync)).Single().Args[0]!;
        overflow.ReceiverId.Should().Be((PlayerId)OWNER);
        overflow.Amount.Should().Be(passedOn);
        overflow.EarningsCategory.Should().Be(VaultRewardCategoryType.WiredChest);
        room.Fakes.Log.Of("SendPersistentAsync")
            .Select(x => (x.Args[0], x.Args[1]))
            .Should()
            .Equal(((PlayerId)OWNER, "wired_chests.earnings"));

        static WiredChestSummarySnapshot CreditsHeld(int credits) =>
            WiredChestSummarySnapshot.Empty with
            {
                Coins = credits,
                MaxCapacity = 5000,
            };
    }

    // The payment goes in chest by chest, each its own transaction. When the second half was
    // refused (an offered credit furni had left the inventory since), the furni already paid
    // stayed in the owner's chest and the player was told the trade had failed.
    [Fact]
    public async Task A_payment_whose_second_half_fails_gives_the_first_half_back()
    {
        var (room, _) = CreateRoomWithContract();
        await AddChestAsync(room, FURNI_CHEST, coins: false);
        await AddChestAsync(room, COIN_CHEST, coins: true);
        EnterPlayer(room);

        var deposits = 0;
        room.Fakes.Handlers[nameof(IWiredChestGrain.DepositAsync)] = _ =>
            Task.FromResult(
                ++deposits == 1
                    ? Moved(ChestHolding(1))
                    : WiredChestMoveResultSnapshot.Failed(
                        WiredTransactionFailureType.Invalid,
                        ChestHolding(0)
                    )
            );
        room.Fakes.Handlers[nameof(IWiredChestGrain.WithdrawAsync)] = _ =>
            Task.FromResult(Moved(ChestHolding(0)));
        var heard = new HeardEvents();
        room.Module<RoomEventModule>().Register(heard);

        var failure = await room.Room.WiredTransactionSystem.CompleteTradeAsync(
            ActionContext.CreateForPlayer(PLAYER, 1),
            Request([Rule(Furni(Chair, 1), Coins(10))], TradeRequirementRulesType.Single, 1) with
            {
                ChestIds = [FURNI_CHEST, COIN_CHEST],
            },
            [Item(99, CHAIR_SPRITE), Item(98, 0, "CF_10_goldbar")],
            times: 1,
            Ct
        );

        failure.Should().Be(WiredTransactionFailureType.Invalid);
        var returned = (WiredChestWithdrawRequest)
            room.Fakes.Log.Of(nameof(IWiredChestGrain.WithdrawAsync)).Single().Args[0]!;
        returned.ReceiverId.Should().Be((PlayerId)PLAYER);
        returned.Amount.Should().Be(1);
        returned.Order.Should().Be(WiredChestIterationMode.LastInFirstOut);
        heard.Events.OfType<WiredTransactionFailedEvent>().Should().ContainSingle();
        heard.Events.OfType<WiredTransactionCompletedEvent>().Should().BeEmpty();
    }

    // A chest call that threw left the room with the exception: no Transaction Failed for the
    // triggers, and a count of the chest from before the move.
    [Fact]
    public async Task A_payment_the_chest_throws_on_fails_the_transaction_and_recounts_the_chest()
    {
        var (room, _) = CreateRoomWithContract();
        var chest = await AddChestAsync(room, FURNI_CHEST, coins: false);
        EnterPlayer(room);

        room.Fakes.Handlers[nameof(IWiredChestGrain.DepositAsync)] = _ =>
            Task.FromException<WiredChestMoveResultSnapshot>(new TimeoutException("chest"));
        room.Fakes.Handlers[nameof(IWiredChestGrain.GetSummaryAsync)] = _ =>
            Task.FromResult(ChestHolding(3));
        var heard = new HeardEvents();
        room.Module<RoomEventModule>().Register(heard);

        var failure = await room.Room.WiredTransactionSystem.CompleteTradeAsync(
            ActionContext.CreateForPlayer(PLAYER, 1),
            Request([Rule(Furni(Chair, 1))], TradeRequirementRulesType.Single, 1) with
            {
                ChestIds = [FURNI_CHEST],
            },
            [Item(99, CHAIR_SPRITE)],
            times: 1,
            Ct
        );

        failure.Should().Be(WiredTransactionFailureType.InternalError);
        chest.Summary.ItemCount.Should().Be(3);
        room.Fakes.Log.Of(nameof(IWiredChestGrain.WithdrawAsync)).Should().BeEmpty();
        heard.Events.OfType<WiredTransactionFailedEvent>().Should().ContainSingle();
    }

    private const int FURNI_CHEST = 100;
    private const int COIN_CHEST = 101;

    private static async Task<FurnitureWiredChestLogic> AddChestAsync(
        RoomHarness room,
        int id,
        bool coins
    )
    {
        var item = room.CreateFloorItem(
            id,
            coins ? 4 : 3,
            3,
            Altitude.Zero,
            name: coins ? "wf_storage_coins1" : "wf_storage_furni1",
            logic: coins ? "wired_chest_coins" : "wired_chest_furni",
            createLogic: (stuffDataFactory, ctx) =>
                coins
                    ? new FurnitureWiredCoinsChestLogic(stuffDataFactory, ctx)
                    : new FurnitureWiredFurniChestLogic(stuffDataFactory, ctx)
        );
        room.AddToRoom(item);
        var chest = (FurnitureWiredChestLogic)item.Logic;
        await chest.SetMapDataAsync(
            new Dictionary<string, string>
            {
                [WiredChestData.IS_WIRED_ENABLED] = WiredChestData.TRUE,
                [WiredChestData.LOCKED] = WiredChestData.FALSE,
                [WiredChestData.CAPACITY] = "1000",
            },
            refresh: false
        );
        typeof(FurnitureWiredChestLogic)
            .GetProperty(nameof(FurnitureWiredChestLogic.Summary))!
            .SetValue(chest, ChestHolding(0));

        return chest;
    }

    private static void EnterPlayer(RoomHarness room)
    {
        var player = room.Fakes.Create<Turbo.Primitives.Rooms.Object.Avatars.IRoomPlayer>(PLAYER);
        room.Fakes.Handlers["get_PlayerId"] = call =>
            call.Key is PLAYER ? (PlayerId)PLAYER : Fakes.NotHandled;
        room.Fakes.Handlers["get_Name"] = call => call.Key is PLAYER ? "player" : Fakes.NotHandled;
        room.State.AvatarsByPlayerId[PLAYER] = PLAYER;
        room.State.AvatarsByObjectId[PLAYER] = player;
    }

    private static WiredChestSummarySnapshot ChestHolding(int items) =>
        WiredChestSummarySnapshot.Empty with
        {
            ItemCount = items,
            MaxCapacity = 1000,
        };

    private static WiredChestMoveResultSnapshot Moved(WiredChestSummarySnapshot summary) =>
        new()
        {
            Failure = null,
            TransactionId = 1,
            Coins = 0,
            Items = [],
            Summary = summary,
        };

    private sealed class HeardEvents : IRoomEventListener
    {
        public List<RoomEvent> Events { get; } = [];

        public Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct)
        {
            Events.Add(evt);

            return Task.CompletedTask;
        }
    }

    private static IWiredTradeGrain TradeGrain(Fakes fakes) =>
        (IWiredTradeGrain)GrainHarness.Create<WiredTradeGrain>(fakes, playerId: PLAYER);

    private static (RoomHarness Room, FurnitureWiredContractLogic Contract) CreateRoomWithContract(
        bool reward = false
    )
    {
        var room = new RoomHarness();
        room.State.IsRightsLoaded = true;

        // Furni tell the room when their stuff data changes.
        room.Room._roomOutbound = room.Fakes.Create<IAsyncStream<RoomOutboundSnapshot>>(
            "room-stream"
        );

        // The room's owner may modify its wired whatever the masks say.
        var info = (RoomSnapshot)RuntimeHelpers.GetUninitializedObject(typeof(RoomSnapshot)) with
        {
            RoomId = (RoomId)1,
            OwnerId = (PlayerId)1,
        };
        room.State.RoomSnapshot = info;

        var item = room.CreateFloorItem(
            CONTRACT,
            2,
            2,
            Altitude.Zero,
            name: reward ? "wf_contract_reward" : "wf_contract_payment",
            logic: reward ? "wired_contract_reward" : "wired_contract_payment",
            createLogic: (stuffDataFactory, ctx) =>
                reward
                    ? new FurnitureWiredRewardContractLogic(stuffDataFactory, ctx)
                    : new FurnitureWiredPaymentContractLogic(stuffDataFactory, ctx)
        );

        room.AddToRoom(item);

        return (room, (FurnitureWiredContractLogic)item.Logic);
    }

    private static WiredContractSnapshot Contract(
        ImmutableArray<TradeRequirementRuleSnapshot> give
    ) =>
        new()
        {
            ContractId = CONTRACT,
            Type = WiredContractType.Payment,
            Definition = new() { YouGive = give, YouGet = null },
            PaymentMode = WiredContractPaymentMode.Specific,
        };

    private static WiredContractTradeRequest Request(
        ImmutableArray<TradeRequirementRuleSnapshot> give,
        TradeRequirementRulesType rulesType,
        int multiplier
    ) =>
        new()
        {
            RoomId = 1,
            SourceId = CONTRACT,
            Contract = Contract(give),
            RulesType = rulesType,
            Multiplier = multiplier,
            ChestIds = [100],
            TimeoutSeconds = 0,
        };

    private static TradeRequirementRuleSnapshot Rule(params TradeRequirementNodeSnapshot[] nodes) =>
        new() { Nodes = [.. nodes] };

    private static TradeRequirementNodeSnapshot Furni(ChestItemTypeSnapshot type, int amount) =>
        new()
        {
            Type = TradeRequirementNodeType.Furni,
            Amount = amount,
            ItemType = type,
        };

    private static TradeRequirementNodeSnapshot Coins(int amount) =>
        new()
        {
            Type = TradeRequirementNodeType.Coin,
            Amount = amount,
            ItemType = null,
        };

    private static ChestItemTypeSnapshot Type(int sprite) =>
        new()
        {
            IsWallItem = false,
            TypeId = sprite,
            LegacyPosterId = "",
        };

    private static FurnitureItemSnapshot Item(int id, int sprite, string? name = null) =>
        new()
        {
            ItemId = id,
            SpriteId = sprite,
            OwnerId = PLAYER,
            OwnerName = "player",
            Definition = new FurnitureDefinitionSnapshot
            {
                Id = sprite,
                SpriteId = sprite,
                Name = name ?? $"furni{sprite}",
                ProductType = ProductType.Floor,
                FurniCategory = FurnitureCategory.Default,
                LogicName = "default_floor",
                TotalStates = 1,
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
            },
            StuffData = new LegacyStuffSnapshot { StuffBitmask = 0, Data = "" },
            ExtraData = "",
            SecondsToExpiration = 0,
            HasRentPeriodStarted = false,
            RoomId = -1,
        };
}
