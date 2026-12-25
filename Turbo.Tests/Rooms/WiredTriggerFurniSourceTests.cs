using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.Bot;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Counters;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredTrading;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The triggers whose editor offers "selector furni" beside the picked furni listen on the furni
/// of the source they were saved with. Counter Reaches Time, the transaction triggers and Bot
/// Reaches Furni asked their own picks whatever the source was.
/// </summary>
public sealed class WiredTriggerFurniSourceTests
{
    private const int BOX = 1;
    private const int FIRST = 20;
    private const int SECOND = 21;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(WiredFurniSourceType.SelectedItems, FIRST, true)]
    [InlineData(WiredFurniSourceType.SelectedItems, SECOND, false)]
    [InlineData(WiredFurniSourceType.SelectorItems, FIRST, false)]
    [InlineData(WiredFurniSourceType.SelectorItems, SECOND, true)]
    public async Task Counter_reaches_time_listens_on_the_counters_of_its_source(
        WiredFurniSourceType source,
        int ticking,
        bool fires
    )
    {
        AddCounter(FIRST, 3, 3);
        AddCounter(SECOND, 4, 4);
        var trigger = _room.AddBox<WiredTriggerCounterReachesTime>(
            BOX,
            0,
            0,
            "wf_trg_clock_counter"
        );

        // Three seconds; the box picks the first counter, the selector names the second.
        await SaveAsync(source, [FIRST], intParams: [3, 0, 0]);

        (
            await FiresAsync(
                trigger,
                new WiredClockTickEvent
                {
                    RoomId = 1,
                    CausedBy = ActionContext.CreateForSystem(1),
                    ObjectId = ticking,
                    HalfSeconds = 6,
                }
            )
        )
            .Should()
            .Be(fires);
    }

    // A box on 0:05 with a Banzai counter picked was saved, and fired as the counter had five
    // seconds left (official client capture 2026-12-24, qlab-ctx32 s6). It was refused.
    [Fact]
    public async Task Counter_reaches_time_takes_a_game_timer_which_counts_down()
    {
        _room.AddFloorItem(FIRST, 3, 3, "bb_counter", createLogic: (factory, ctx) =>
            new FurnitureGameTimerLogic(factory, ctx)
        );
        _room.AddBox<WiredTriggerCounterReachesTime>(BOX, 0, 0, "wf_trg_clock_counter");

        (
            await _room.SaveWithResultAsync<UpdateTriggerMessage>(
                BOX,
                intParams: [3, 0, 0],
                stuffIds: [FIRST],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .ErrorKey.Should()
            .BeNull();
    }

    [Theory]
    [InlineData(WiredFurniSourceType.SelectedItems, FIRST, true)]
    [InlineData(WiredFurniSourceType.SelectedItems, SECOND, false)]
    [InlineData(WiredFurniSourceType.SelectorItems, FIRST, false)]
    [InlineData(WiredFurniSourceType.SelectorItems, SECOND, true)]
    public async Task Transaction_completed_listens_on_the_contracts_of_its_source(
        WiredFurniSourceType source,
        int contract,
        bool fires
    )
    {
        AddContract(FIRST, 3, 3);
        AddContract(SECOND, 4, 4);
        var trigger = _room.AddBox<WiredTriggerTransactionCompleted>(
            BOX,
            0,
            0,
            "wf_trg_transaction_completed"
        );

        await SaveAsync(source, [FIRST]);

        (
            await FiresAsync(
                trigger,
                new WiredTransactionCompletedEvent
                {
                    RoomId = 1,
                    CausedBy = ActionContext.CreateForWired(1),
                    PlayerId = (PlayerId)105,
                    SourceId = contract,
                    Multiplier = 1,
                }
            )
        )
            .Should()
            .Be(fires);
    }

    [Theory]
    [InlineData(WiredFurniSourceType.SelectedItems, FIRST, true)]
    [InlineData(WiredFurniSourceType.SelectedItems, SECOND, false)]
    [InlineData(WiredFurniSourceType.SelectorItems, FIRST, false)]
    [InlineData(WiredFurniSourceType.SelectorItems, SECOND, true)]
    public async Task Bot_reaches_furni_listens_on_the_furni_of_its_source(
        WiredFurniSourceType source,
        int reached,
        bool fires
    )
    {
        _room.AddFloorItem(FIRST, 3, 3);
        _room.AddFloorItem(SECOND, 4, 4);
        var trigger = _room.AddBox<WiredTriggerBotReachesItem>(BOX, 0, 0, "wf_trg_bot_reached_stf");

        // Any bot: the bots are a selector's, which does not narrow the event.
        await SaveAsync(
            source,
            [FIRST],
            playerSources:
            [
                [WiredPlayerSourceType.SelectorUsers],
            ]
        );

        (
            await FiresAsync(
                trigger,
                new BotReachedItemEvent
                {
                    RoomId = 1,
                    CausedBy = ActionContext.CreateForSystem(1),
                    BotObjectId = 7,
                    BotName = "frank",
                    FurniId = reached,
                }
            )
        )
            .Should()
            .Be(fires);
    }

    private void AddCounter(int id, int x, int y) =>
        _room.AddFloorItem(id, x, y, "wf_upcounter1", createLogic: (factory, ctx) =>
            new FurnitureCounterClockLogic(factory, ctx)
        );

    private void AddContract(int id, int x, int y) =>
        _room.AddFloorItem(id, x, y, "wired_contract_payment", createLogic: (factory, ctx) =>
            new FurnitureWiredPaymentContractLogic(factory, ctx)
        );

    private async Task SaveAsync(
        WiredFurniSourceType source,
        int[] picks,
        int[]? intParams = null,
        WiredPlayerSourceType[][]? playerSources = null
    ) =>
        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                BOX,
                intParams: intParams,
                stuffIds: picks,
                furniSources:
                [
                    [source],
                ],
                playerSources: playerSources
            )
        )
            .Should()
            .BeTrue();

    // As the stack asks a trigger: the event first, then the selection once the selectors have
    // run. The selector names the second furni.
    private async Task<bool> FiresAsync(FurnitureWiredTriggerLogic trigger, RoomEvent evt) =>
        await trigger.MatchesEventAsync(evt, Ct)
        && await trigger.CanTriggerAsync(
            new WiredProcessingContext(_room.Harness.Room)
            {
                Event = evt,
                Stack = _room.Harness.Fakes.Create<IWiredStack>(),
                SelectorPool = new WiredSelectionSet { SelectedFurniIds = { SECOND } },
            },
            Ct
        );
}
