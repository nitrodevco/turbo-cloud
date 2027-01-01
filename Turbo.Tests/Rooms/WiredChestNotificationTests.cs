using System.Collections.Immutable;
using FluentAssertions;
using Orleans;
using Orleans.Streams;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Notifications;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Grains;
using Turbo.Primitives.WiredTrading.Snapshots;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredTrading;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A chest's owner is told what happened to it as they asked in its notification settings: a
/// guest's donation or withdrawal, a wired move, the chest filling up or running empty, each a
/// persistent <c>wired_chests.*</c> bubble with the chest's name, who did it and a link to the
/// room; nothing they did not tick, wired-only kinds only on a wired chest, and nothing while
/// they are in the room when they asked for "Only when I am not in the room".
/// </summary>
public class WiredChestNotificationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const int CHEST = 7;
    private const int OWNER = 1;
    private const int GUEST = 5;

    [Fact]
    public async Task A_guests_donation_tells_the_owner_with_the_chest_name_and_a_room_link()
    {
        var (room, _) = await CreateChestAsync(wired: false, donation: true);
        StubMove(room, nameof(IWiredChestGrain.DepositAsync), items: 1);

        await room.Room.DepositIntoWiredChestAsync(Guest(), CHEST, [99], Ct);

        var notice = Notices(room).Should().ContainSingle().Subject;
        notice.Args[0].Should().Be((PlayerId)OWNER);
        notice.Args[1].Should().Be("wired_chests.donation");
        var parameters = (ImmutableDictionary<string, string>)notice.Args[2]!;
        parameters["chest_name"].Should().Be("Bank");
        parameters["user_name"].Should().Be($"player{GUEST}");
        // What Habbo's chest notices carry (official client captures 2026-10-24, 14 of 14).
        parameters["linkUrl"].Should().Be("navigator/ask_forward/1");
    }

    [Fact]
    public async Task Nothing_is_sent_for_a_kind_the_owner_did_not_tick()
    {
        var (room, _) = await CreateChestAsync(wired: false, donation: false);
        StubMove(room, nameof(IWiredChestGrain.DepositAsync), items: 1);

        await room.Room.DepositIntoWiredChestAsync(Guest(), CHEST, [99], Ct);

        Notices(room).Should().BeEmpty();
    }

    [Fact]
    public async Task The_owners_own_deposit_is_no_donation()
    {
        var (room, _) = await CreateChestAsync(wired: false, donation: true);
        StubMove(room, nameof(IWiredChestGrain.DepositAsync), items: 1);

        await room.Room.DepositIntoWiredChestAsync(
            ActionContext.CreateForPlayer(OWNER, 1),
            CHEST,
            [99],
            Ct
        );

        Notices(room).Should().BeEmpty();
    }

    [Fact]
    public async Task Only_when_not_in_the_room_holds_back_while_the_owner_is_there()
    {
        var (room, _) = await CreateChestAsync(
            wired: false,
            donation: true,
            mode: WiredChestNotifyMode.OnlyWhenNotInRoom
        );
        StubMove(room, nameof(IWiredChestGrain.DepositAsync), items: 1);

        await room.Room.DepositIntoWiredChestAsync(Guest(), CHEST, [99], Ct);

        Notices(room).Should().BeEmpty();
    }

    [Fact]
    public async Task Only_when_not_in_the_room_tells_an_owner_who_is_away()
    {
        var (room, _) = await CreateChestAsync(
            wired: false,
            donation: true,
            mode: WiredChestNotifyMode.OnlyWhenNotInRoom,
            ownerInRoom: false
        );
        StubMove(room, nameof(IWiredChestGrain.DepositAsync), items: 1);

        await room.Room.DepositIntoWiredChestAsync(Guest(), CHEST, [99], Ct);

        Notices(room).Should().ContainSingle(x => (string)x.Args[1]! == "wired_chests.donation");
    }

    [Fact]
    public async Task A_deposit_that_fills_the_chest_says_it_is_full()
    {
        var (room, _) = await CreateChestAsync(wired: false, donation: false, full: true);
        StubMove(room, nameof(IWiredChestGrain.DepositAsync), items: 1000);

        await room.Room.DepositIntoWiredChestAsync(Guest(), CHEST, [99], Ct);

        Notices(room).Should().ContainSingle(x => (string)x.Args[1]! == "wired_chests.chest_full");
    }

    // action.46.R3c (two accounts): give furni "all" emptying the chest told the owner chest_empty,
    // then chest_wired_transaction (official client capture 2026-10-24T16-15-50, 1/1).
    [Fact]
    public async Task A_wired_give_that_empties_a_wired_chest_says_empty_then_wired()
    {
        var (room, chest) = await CreateChestAsync(
            wired: true,
            donation: false,
            empty: true,
            wiredTransaction: true,
            items: 1
        );
        StubMove(room, nameof(IWiredChestGrain.WithdrawAsync), items: 0);

        await chest.GiveAsync(
            GUEST,
            $"player{GUEST}",
            amount: 1,
            itemType: null,
            WiredChestIterationMode.FirstInFirstOut,
            WiredTransactionType.Wired,
            string.Empty,
            earningsCategory: null,
            fromHold: false,
            Ct
        );

        Notices(room)
            .Select(x => (string)x.Args[1]!)
            .Should()
            .Equal("wired_chests.chest_empty", "wired_chests.chest_wired_transaction");
    }

    // Habbo's chest_empty and chest_wired_transaction carry the room link and the chest's name
    // alone, an unnamed furni chest called "your Furni Chest" (official client captures
    // 2026-10-24, 14 of 14; 2026-10-24T16-15-50 with chest_name empty). Ours named the user too.
    [Fact]
    public async Task Empty_and_wired_notices_carry_the_link_and_the_chests_name_only()
    {
        var (room, chest) = await CreateChestAsync(
            wired: true,
            donation: false,
            empty: true,
            wiredTransaction: true,
            items: 1,
            name: ""
        );
        StubMove(room, nameof(IWiredChestGrain.WithdrawAsync), items: 0);

        await chest.GiveAsync(
            GUEST,
            $"player{GUEST}",
            amount: 1,
            itemType: null,
            WiredChestIterationMode.FirstInFirstOut,
            WiredTransactionType.Wired,
            string.Empty,
            earningsCategory: null,
            fromHold: false,
            Ct
        );

        Notices(room)
            .Select(x => (ImmutableDictionary<string, string>)x.Args[2]!)
            .Should()
            .HaveCount(2)
            .And.AllSatisfy(parameters =>
                parameters
                    .Should()
                    .BeEquivalentTo(
                        new Dictionary<string, string>
                        {
                            ["linkUrl"] = "navigator/ask_forward/1",
                            ["chest_name"] = "your Furni Chest",
                        }
                    )
            );
    }

    [Fact]
    public async Task Wired_only_kinds_stay_silent_on_a_chest_without_wired()
    {
        var (room, chest) = await CreateChestAsync(
            wired: false,
            donation: false,
            empty: true,
            wiredTransaction: true,
            items: 1
        );
        StubMove(room, nameof(IWiredChestGrain.WithdrawAsync), items: 0);

        await chest.GiveAsync(
            GUEST,
            $"player{GUEST}",
            amount: 1,
            itemType: null,
            WiredChestIterationMode.FirstInFirstOut,
            WiredTransactionType.Wired,
            string.Empty,
            earningsCategory: null,
            fromHold: false,
            Ct
        );

        Notices(room).Should().BeEmpty();
    }

    // For an owner who is offline a notice is a database write, and the room waited for it inside
    // its tick. Two such writes at once could also be kept in either order, so the second starts
    // only once the first is done.
    [Fact]
    public async Task The_room_does_not_wait_for_the_notices_and_sends_them_one_after_the_other()
    {
        var (room, chest) = await CreateChestAsync(
            wired: true,
            donation: false,
            empty: true,
            wiredTransaction: true,
            items: 1
        );
        StubMove(room, nameof(IWiredChestGrain.WithdrawAsync), items: 0);
        var answer = HoldNotices(room);

        await GiveAsync(chest);

        Kinds(room).Should().Equal("wired_chests.chest_empty");

        answer.SetResult(PlayerNoticeDelivery.Offline);
        await UnloadAsync(room, Ct);

        Kinds(room)
            .Should()
            .Equal("wired_chests.chest_empty", "wired_chests.chest_wired_transaction");
    }

    [Fact]
    public async Task What_a_full_chest_passes_on_is_told_after_the_payment_and_waited_for_by_nobody()
    {
        var (room, chest) = await CreateChestAsync(
            wired: true,
            donation: false,
            wiredTransaction: true,
            items: 1000
        );
        StubMove(room, nameof(IWiredChestGrain.DepositAsync), items: 1001);
        StubMove(room, nameof(IWiredChestGrain.WithdrawAsync), items: 1000);
        var answer = HoldNotices(room);

        await PayAsync(chest, GUEST, WiredTransactionType.ContractPayment);
        var passedOn = await chest
            .OverflowToOwnerAsync(WiredTransactionType.ContractPayment, string.Empty, Ct)
            .WaitAsync(TimeSpan.FromSeconds(5), Ct);

        passedOn.Should().BeTrue();
        answer.SetResult(PlayerNoticeDelivery.Offline);
        await UnloadAsync(room, Ct);

        Kinds(room).Should().Equal("wired_chests.chest_wired_transaction", "wired_chests.earnings");
    }

    [Fact]
    public async Task A_notice_that_fails_does_not_hold_back_the_next()
    {
        var (room, chest) = await CreateChestAsync(
            wired: true,
            donation: false,
            empty: true,
            wiredTransaction: true,
            items: 1
        );
        StubMove(room, nameof(IWiredChestGrain.WithdrawAsync), items: 0);
        room.Fakes.Handlers[nameof(IPlayerNoticeService.SendPersistentAsync)] = _ =>
            Task.FromException<PlayerNoticeDelivery>(new InvalidOperationException("no answer"));

        await GiveAsync(chest);

        Kinds(room)
            .Should()
            .Equal("wired_chests.chest_empty", "wired_chests.chest_wired_transaction");
    }

    [Fact]
    public async Task Past_the_limit_the_oldest_notice_waiting_is_dropped()
    {
        var (room, chest) = await CreateChestAsync(wired: false, donation: true);
        room.Room.UseWiredChestConfig(new WiredChestConfig { MaxPendingNotices = 2 });
        StubMove(room, nameof(IWiredChestGrain.DepositAsync), items: 1);
        var answer = HoldNotices(room);

        for (var guest = 11; guest <= 14; guest++)
            await PayAsync(chest, guest, WiredTransactionType.Manual);

        answer.SetResult(PlayerNoticeDelivery.Offline);
        await UnloadAsync(room, Ct);

        // The first was already on its way; 13 and 14 are the newest two that waited.
        Notices(room)
            .Select(x => ((ImmutableDictionary<string, string>)x.Args[2]!)["user_name"])
            .Should()
            .Equal("player11", "player13", "player14");
    }

    [Fact]
    public async Task A_room_that_must_go_does_not_wait_forever_for_a_notice()
    {
        var (room, chest) = await CreateChestAsync(wired: false, donation: true);
        StubMove(room, nameof(IWiredChestGrain.DepositAsync), items: 1);
        HoldNotices(room);
        await PayAsync(chest, GUEST, WiredTransactionType.Manual);

        using var outOfTime = new CancellationTokenSource();
        var unloading = UnloadAsync(room, outOfTime.Token);

        unloading.IsCompleted.Should().BeFalse("the notice is still on its way");

        await outOfTime.CancelAsync();
        await unloading.WaitAsync(TimeSpan.FromSeconds(5), Ct);
    }

    // Both have five seconds, so that a chest which does wait for a notice fails the test instead
    // of hanging the run.
    private static Task GiveAsync(FurnitureWiredChestLogic chest) =>
        chest
            .GiveAsync(
                GUEST,
                $"player{GUEST}",
                amount: 1,
                itemType: null,
                WiredChestIterationMode.FirstInFirstOut,
                WiredTransactionType.Wired,
                string.Empty,
                earningsCategory: null,
                fromHold: false,
                Ct
            )
            .WaitAsync(TimeSpan.FromSeconds(5), Ct);

    private static Task PayAsync(
        FurnitureWiredChestLogic chest,
        int playerId,
        WiredTransactionType type
    ) =>
        chest
            .TakePaymentAsync(playerId, $"player{playerId}", [99], type, string.Empty, Ct)
            .WaitAsync(TimeSpan.FromSeconds(5), Ct);

    /// <summary>From now on no notice is done until the returned answer is given.</summary>
    private static TaskCompletionSource<PlayerNoticeDelivery> HoldNotices(RoomHarness room)
    {
        var answer = new TaskCompletionSource<PlayerNoticeDelivery>();

#pragma warning disable VSTHRD003 // The notice is deliberately not done until the test answers it.
        room.Fakes.Handlers[nameof(IPlayerNoticeService.SendPersistentAsync)] = _ => answer.Task;
#pragma warning restore VSTHRD003

        return answer;
    }

    /// <summary>Unloads the room, which first sends the notices still waiting.</summary>
    private static Task UnloadAsync(RoomHarness room, CancellationToken ct) =>
        ((Grain)room.Room).OnDeactivateAsync(new(DeactivationReasonCode.None, ""), ct);

    private static IEnumerable<string> Kinds(RoomHarness room) =>
        Notices(room).Select(x => (string)x.Args[1]!);

    private static ActionContext Guest() => ActionContext.CreateForPlayer(GUEST, 1);

    private static List<FakeCall> Notices(RoomHarness room) =>
        room.Fakes.Log.Of(nameof(IPlayerNoticeService.SendPersistentAsync)).ToList();

    private static void StubMove(RoomHarness room, string method, int items) =>
        room.Fakes.Handlers[method] = _ =>
            Task.FromResult(
                new WiredChestMoveResultSnapshot
                {
                    Failure = null,
                    TransactionId = 1,
                    Coins = 0,
                    Items = [],
                    Summary = Summary(items),
                }
            );

    private static WiredChestSummarySnapshot Summary(int items) =>
        WiredChestSummarySnapshot.Empty with
        {
            ItemCount = items,
            MaxCapacity = 1000,
        };

    private static async Task<(RoomHarness Room, FurnitureWiredChestLogic Chest)> CreateChestAsync(
        bool wired,
        bool donation,
        WiredChestNotifyMode mode = WiredChestNotifyMode.Always,
        bool ownerInRoom = true,
        bool full = false,
        bool empty = false,
        bool wiredTransaction = false,
        int items = 0,
        string name = "Bank"
    )
    {
        var room = new RoomHarness();
        room.Room._roomOutbound = room.Fakes.Create<IAsyncStream<RoomOutboundSnapshot>>(
            "room-stream"
        );

        var item = room.CreateFloorItem(
            CHEST,
            2,
            2,
            Altitude.Zero,
            name: "wf_storage_furni1",
            logic: "wired_chest_furni",
            createLogic: (stuffDataFactory, ctx) =>
                new FurnitureWiredFurniChestLogic(stuffDataFactory, ctx)
        );
        room.AddToRoom(item);
        var chest = (FurnitureWiredChestLogic)item.Logic;

        room.Fakes.Handlers["get_PlayerId"] = call =>
            call.Interface == typeof(IRoomPlayer) && call.Key is int id
                ? (PlayerId)id
                : Fakes.NotHandled;
        room.Fakes.Handlers["get_Name"] = call =>
            call.Interface == typeof(IRoomPlayer) && call.Key is int id
                ? $"player{id}"
                : Fakes.NotHandled;
        AddPlayer(room, OWNER);
        AddPlayer(room, GUEST);
        room.Fakes.Handlers[nameof(IWiredChestGrain.GetSummaryAsync)] = _ =>
            Task.FromResult(Summary(items));

        var owner = ActionContext.CreateForPlayer(OWNER, 1);
        await room.Room.InteractWithItemAsync(
            owner,
            CHEST,
            new SetChestPreferencesInteraction
            {
                Name = name,
                Description = "",
                EveryoneCanOpen = true,
                EveryoneCanDonate = true,
                StateMode = default,
                PreviewMode = WiredChestPreviewMode.None,
                PreviewAmount = 1,
                WiredEnabled = wired,
            },
            Ct
        );
        await room.Room.InteractWithItemAsync(
            owner,
            CHEST,
            new SetChestNotificationPreferencesInteraction
            {
                NotifyMode = mode,
                OnChestFull = full,
                OnDonation = donation,
                OnWithdraw = false,
                OnChestEmpty = empty,
                OnWiredTransaction = wiredTransaction,
            },
            Ct
        );
        await chest.SetLockedAsync(false);

        // The summary the chest mirrors before the move.
        await chest.OnAttachAsync(Ct);

        if (!ownerInRoom)
            RemovePlayer(room, OWNER);

        room.Fakes.Log.Calls.Clear();

        return (room, chest);
    }

    private static void AddPlayer(RoomHarness room, int playerId)
    {
        var player = room.Fakes.Create<IRoomPlayer>(playerId);

        room.State.AvatarsByPlayerId[playerId] = playerId;
        room.State.AvatarsByObjectId[playerId] = player;
    }

    private static void RemovePlayer(RoomHarness room, int playerId)
    {
        room.State.AvatarsByPlayerId.Remove(playerId);
        room.State.AvatarsByObjectId.Remove(playerId);
    }
}
