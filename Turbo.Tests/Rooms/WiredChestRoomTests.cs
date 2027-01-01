using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using FluentAssertions;
using Orleans;
using Orleans.Streams;
using Turbo.Messages.Registry;
using Turbo.PacketHandlers.Vault;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Furniture.StuffData;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Messages.Incoming.Vault;
using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Vault;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Primitives.Trading.Enums;
using Turbo.Primitives.WiredTrading;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Grains;
using Turbo.Primitives.WiredTrading.Snapshots;
using Turbo.Rooms.Grains.WiredTrading;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredTrading;
using Turbo.Rooms.Wired.Variables.Furniture.Smart;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Who may do what with a wired chest in a room, and the trade window that fills one:
/// a chest is locked when placed, only its owner takes from a plain chest, and a deposit goes
/// through only once accepted and confirmed, with only what the chest takes.
/// </summary>
public class WiredChestRoomTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const int CHEST = 7;
    private const int OWNER = 1;
    private const int GUEST = 5;

    [Fact]
    public async Task A_chest_is_locked_when_placed()
    {
        var (room, chest) = CreateRoomWithChest();

        await chest.OnPlaceAsync(ActionContext.CreateForPlayer(OWNER, 1), Ct);

        chest.IsLocked.Should().BeTrue();
    }

    [Fact]
    public async Task The_owner_upgrades_a_coin_chest_to_a_wired_chest()
    {
        // ChestSettingsUI only fills the preview dropdowns for a furni chest; a coin chest's save
        // carries them unset, as -1.
        var (room, chest) = CreateRoomWithChest(coins: true);
        AddPlayer(room, OWNER);
        StubSummary(room);

        var done = await room.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(OWNER, 1),
            CHEST,
            Preferences(previewMode: (WiredChestPreviewMode)(-1), previewAmount: -1, wired: true),
            Ct
        );

        done.Should().BeTrue();
        chest.IsWiredEnabled.Should().BeTrue();
        room.Fakes.Sent<ChestPreferencesUpdateSuccessMessageComposer>(SendRoute.Direct)
            .Should()
            .ContainSingle(x => x.ChestId == CHEST);
    }

    [Fact]
    public async Task A_furni_chest_saves_with_its_preview_amount_unpicked()
    {
        var (room, chest) = CreateRoomWithChest();
        AddPlayer(room, OWNER);
        StubSummary(room);

        var done = await room.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(OWNER, 1),
            CHEST,
            Preferences(previewMode: WiredChestPreviewMode.None, previewAmount: 0, wired: false),
            Ct
        );

        done.Should().BeTrue();
        chest.Settings.PreviewAmount.Should().Be(1);
        room.Fakes.Sent<ChestPreferencesUpdateSuccessMessageComposer>(SendRoute.Direct)
            .Should()
            .ContainSingle(x => x.ChestId == CHEST);
    }

    [Theory]
    [InlineData("bad chest", "", "wiredfurni.error.unacceptable_chest_name")]
    [InlineData("chest", "a bad one", "wiredfurni.error.unacceptable_chest_desc")]
    public async Task A_name_or_description_the_filter_would_change_is_refused_with_Habbos_text(
        string name,
        string description,
        string errorKey
    )
    {
        var (room, _) = CreateRoomWithChest();
        AddPlayer(room, OWNER);
        StubSummary(room);
        room.Room.UseWordFilter(new BadIsUncleanFilter());

        var done = await room.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(OWNER, 1),
            CHEST,
            Preferences(
                previewMode: WiredChestPreviewMode.None,
                previewAmount: 1,
                wired: false
            ) with
            {
                Name = name,
                Description = description,
            },
            Ct
        );

        done.Should().BeFalse();
        room.Fakes.Sent<WiredValidationErrorEventMessageComposer>(SendRoute.Direct)
            .Should()
            .ContainSingle(x => x.LocalizationKey == errorKey);
        room.Fakes.Sent<ChestPreferencesUpdateSuccessMessageComposer>(SendRoute.Direct)
            .Should()
            .BeEmpty();
    }

    /// <summary>
    /// "Both the room owner and chest owner can lock chests. Only the chest owner can unlock
    /// chests." (<c>wiredchests.lock_info.rule_6</c>), and the window enables the checkbox for
    /// those two alone. Ours let anyone who may modify wired lock a wired chest.
    /// </summary>
    [Fact]
    public async Task A_player_who_may_modify_wired_cannot_lock_someone_elses_chest()
    {
        var (room, chest) = CreateRoomWithChest();
        AddPlayer(room, OWNER);
        StubSummary(room);
        room.State.PlayerIdsWithRights.Add(GUEST);
        room.State.RoomSnapshot = (RoomSnapshot)
            RuntimeHelpers.GetUninitializedObject(typeof(RoomSnapshot)) with
        {
            RoomId = 1,
            OwnerId = OWNER,
            Name = "test",
            WiredModifyPermissionMask = WiredPermissionFlags.Rights,
        };

        (
            await room.Room.InteractWithItemAsync(
                ActionContext.CreateForPlayer(OWNER, 1),
                CHEST,
                Preferences(WiredChestPreviewMode.None, 1, wired: true),
                Ct
            )
        )
            .Should()
            .BeTrue();
        await chest.SetLockedAsync(false);

        var done = await room.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(GUEST, 1),
            CHEST,
            new SetChestOptionsInteraction
            {
                Locked = true,
                AutoLock = false,
                Capacity = 0,
            },
            Ct
        );

        done.Should().BeFalse();
        chest.IsLocked.Should().BeFalse();
    }

    // The chest answers a withdrawal of nothing (official client capture 2026-12-25, qlab-ctx68).
    // Ours dropped the packet.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_withdrawal_of_nothing_reaches_the_chest(bool credits)
    {
        var fakes = new Fakes();
        var ctx = new MessageContext(fakes.Create<ISessionContext>(), OWNER, 1);

        if (credits)
            await new WithdrawCoinsFromChestMessageHandler(
                fakes.Create<IGrainFactory>()
            ).HandleAsync(
                new WithdrawCoinsFromChestMessage { ChestId = CHEST, Amount = 0 },
                ctx,
                Ct
            );
        else
            await new WithdrawItemsFromChestMessageHandler(
                fakes.Create<IGrainFactory>()
            ).HandleAsync(
                new WithdrawItemsFromChestMessage
                {
                    ChestId = CHEST,
                    ItemType = new()
                    {
                        IsWallItem = false,
                        TypeId = 179,
                        LegacyPosterId = "",
                    },
                    Amount = 0,
                },
                ctx,
                Ct
            );

        fakes
            .Log.Of(nameof(IRoomGrain.InteractWithItemAsync))
            .SelectMany(x => x.Args)
            .OfType<WithdrawFromChestInteraction>()
            .Should()
            .ContainSingle(x => x.Amount == 0);
    }

    [Fact]
    public async Task A_guest_cannot_take_from_a_plain_chest()
    {
        var (room, _) = CreateRoomWithChest();
        AddPlayer(room, GUEST);

        var done = await room.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(GUEST, 1),
            CHEST,
            new WithdrawFromChestInteraction { Amount = null, ItemType = null },
            Ct
        );

        done.Should().BeFalse();
        room.Fakes.Log.Of(nameof(IWiredChestGrain.WithdrawAsync)).Should().BeEmpty();
    }

    [Fact]
    public async Task The_owner_takes_from_the_chest_and_is_told_how_it_went()
    {
        var (room, _) = CreateRoomWithChest();
        AddPlayer(room, OWNER);
        // The bubble goes to the room's owner.
        room.State.RoomSnapshot = (RoomSnapshot)
            RuntimeHelpers.GetUninitializedObject(typeof(RoomSnapshot)) with
        {
            RoomId = 1,
            OwnerId = OWNER,
        };
        room.Fakes.Handlers[nameof(IWiredChestGrain.WithdrawAsync)] = _ =>
            Task.FromResult(
                WiredChestMoveResultSnapshot.Failed(
                    WiredTransactionFailureType.Empty,
                    WiredChestSummarySnapshot.Empty
                )
            );

        await room.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(OWNER, 1),
            CHEST,
            new WithdrawFromChestInteraction { Amount = null, ItemType = null },
            Ct
        );

        room.Fakes.Log.Of(nameof(IWiredChestGrain.WithdrawAsync)).Should().ContainSingle();
        room.Fakes.Sent<WiredTransactionFailMessageComposer>(SendRoute.Direct)
            .Should()
            .ContainSingle(x => x.FailureType == WiredTransactionFailureType.Empty);
        // And the room's bubble (official client capture 2026-12-25, qlab-ctx64).
        room.Fakes.Sent<NotificationDialogMessageComposer>()
            .Select(x => x.Parameters["message"])
            .Should()
            .Equal("${room.error.wired.transaction_failure}");
    }

    [Fact]
    public async Task A_player_who_may_not_trade_is_told_8_and_gets_no_deposit_window()
    {
        // Official client capture 2026-10-24 (wired matrix W7, 2 of 2): the chest's owner without
        // the trading pass pressed "Start deposit" and got WiredTransactionFail 8, no window.
        var (room, _) = CreateRoomWithChest();
        AddPlayer(room, OWNER);
        room.Fakes.Handlers["GetTradeStandingAsync"] = _ =>
            Task.FromResult(TradeStandingType.Locked);

        await room.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(OWNER, 1),
            CHEST,
            new StartChestDepositInteraction(),
            Ct
        );

        room.Fakes.Sent<WiredTransactionFailMessageComposer>(SendRoute.Direct)
            .Select(x => x.FailureType)
            .Should()
            .Equal(WiredTransactionFailureType.UserCantTrade);
        room.Fakes.Log.Of(nameof(IWiredTradeGrain.StartChestDepositAsync)).Should().BeEmpty();
    }

    // Official client capture 2026-12-25 (qlab-ctx69 and ctx70): "Start deposit" on a chest with no
    // room answered 19, for a furni and a credit chest, and no window opened. Ours opened it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_deposit_into_a_full_chest_is_told_19_and_opens_no_window(bool coins)
    {
        var (room, chest) = CreateRoomWithChest(coins);
        AddPlayer(room, OWNER);
        await chest.SetMapDataAsync(
            new Dictionary<string, string>
            {
                [WiredChestData.IS_WIRED_ENABLED] = WiredChestData.TRUE,
                [WiredChestData.CAPACITY] = "0",
            },
            refresh: false
        );
        typeof(FurnitureWiredChestLogic)
            .GetProperty(nameof(FurnitureWiredChestLogic.Summary))!
            .SetValue(chest, WiredChestSummarySnapshot.Empty with { MaxCapacity = 1000 });

        await room.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(OWNER, 1),
            CHEST,
            new StartChestDepositInteraction(),
            Ct
        );

        room.Fakes.Sent<WiredTransactionFailMessageComposer>(SendRoute.Direct)
            .Select(x => x.FailureType)
            .Should()
            .Equal(WiredTransactionFailureType.ExceedsCapacity);
        room.Fakes.Log.Of(nameof(IWiredTradeGrain.StartChestDepositAsync)).Should().BeEmpty();
    }

    // The visuals come and go with the state: "false,179;..." in the update that opens the chest,
    // "" in the one that closes it, and ~chest.is_open with them, whatever "everyone can open the
    // chest" says (official client capture 2026-12-25, qlab-ctx53 b0 to b6).
    [Fact]
    public async Task A_chest_shows_its_preview_and_holds_is_open_only_while_it_stands_open()
    {
        var (room, chest) = CreateRoomWithChest();
        var map = (IMapStuffData)chest.StuffData;
        var isOpen = new FurnitureChestIsOpenVariable(room.Room);
        var key = new WiredVariableKey(
            isOpen.GetVarSnapshot().VariableId,
            WiredVariableTargetType.Furni,
            CHEST
        );
        ChestItemTypeSnapshot duck = new()
        {
            IsWallItem = false,
            TypeId = 179,
            LegacyPosterId = "",
        };
        AddPlayer(room, OWNER);
        map.Data[WiredChestData.EVERYONE_CAN_OPEN] = WiredChestData.TRUE;
        room.Fakes.Handlers[nameof(IWiredChestGrain.GetSummaryAsync)] = _ =>
            Task.FromResult(
                WiredChestSummarySnapshot.Empty with
                {
                    ItemCount = 2,
                    Preview = [duck, duck],
                }
            );
        room.Fakes.Handlers[nameof(IWiredChestGrain.OpenAsync)] = _ => Task.FromResult(1);
        room.Fakes.Handlers[nameof(IWiredChestGrain.CloseAsync)] = _ => Task.FromResult(0);

        await chest.OnAttachAsync(Ct);

        map.Data[WiredChestData.VISUALS].Should().BeEmpty();
        isOpen.TryGetValue(key, out _).Should().BeFalse();

        await InteractAsync(room, new OpenChestInteraction());

        chest.GetState().Should().Be(WiredChestData.OPEN_STATE);
        map.Data[WiredChestData.VISUALS].Should().Be("false,179;false,179");
        isOpen.TryGetValue(key, out _).Should().BeTrue();

        await InteractAsync(room, new CloseChestInteraction());

        chest.GetState().Should().Be(WiredChestData.CLOSED_STATE);
        map.Data[WiredChestData.VISUALS].Should().BeEmpty();
        isOpen.TryGetValue(key, out _).Should().BeFalse();
    }

    // Habbo answered the owner's unlock of a chest that is no wired chest with the chest as it was
    // (official client capture 2026-12-25, qlab-ctx52 f0 and ctx53 c0, 3 of 3), and a capacity
    // sent for one too, while it took the auto-lock (qlab-ctx66); the window shows the lock and
    // the capacity on a wired chest alone.
    [Theory]
    [InlineData(true, false, "100")]
    [InlineData(false, true, "1000")]
    public async Task The_owner_unlocks_a_wired_chest_and_no_other(
        bool wired,
        bool stillLocked,
        string capacity
    )
    {
        var (room, chest) = CreateRoomWithChest();
        var map = (IMapStuffData)chest.StuffData;
        AddPlayer(room, OWNER);
        map.Data[WiredChestData.LOCKED] = WiredChestData.TRUE;
        map.Data[WiredChestData.IS_WIRED_ENABLED] = WiredChestData.Flag(wired);
        map.Data[WiredChestData.CAPACITY] = "1000";
        typeof(FurnitureWiredChestLogic)
            .GetProperty(nameof(FurnitureWiredChestLogic.Summary))!
            .SetValue(chest, WiredChestSummarySnapshot.Empty with { MaxCapacity = 1000 });

        await InteractAsync(
            room,
            new SetChestOptionsInteraction
            {
                Locked = false,
                AutoLock = true,
                Capacity = 100,
            }
        );

        chest.IsLocked.Should().Be(stillLocked);
        map.Data[WiredChestData.AUTO_LOCK].Should().Be(WiredChestData.TRUE);
        map.Data[WiredChestData.CAPACITY].Should().Be(capacity);
    }

    private static Task<bool> InteractAsync(RoomHarness room, FurnitureInteraction interaction) =>
        room.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(OWNER, 1),
            CHEST,
            interaction,
            Ct
        );

    [Fact]
    public async Task Opening_a_chest_closes_the_one_the_player_had_open()
    {
        const int OTHER_CHEST = 8;
        var (room, _) = CreateRoomWithChest();
        room.AddToRoom(CreateChest(room, OTHER_CHEST, 3));
        AddPlayer(room, OWNER);
        // Each chest now has a viewer, so the first counts as open when the second opens.
        room.Fakes.Handlers[nameof(IWiredChestGrain.OpenAsync)] = _ => Task.FromResult(1);

        await room.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(OWNER, 1),
            CHEST,
            new OpenChestInteraction(),
            Ct
        );
        await room.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(OWNER, 1),
            OTHER_CHEST,
            new OpenChestInteraction(),
            Ct
        );

        room.Fakes.Log.Of(nameof(IWiredChestGrain.CloseAsync))
            .Should()
            .ContainSingle(x => Equals(x.Key, (long)CHEST) && x.Args.Contains((PlayerId)OWNER));
    }

    [Fact]
    public async Task A_furni_chest_trade_takes_furni_from_the_inventory()
    {
        // An inventory item sits in no room: its snapshot's room id is -1, as the inventory writes it.
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        fakes.Handlers["GetItemSnapshotsAsync"] = _ => Task.FromResult(Offer("rare_dragonlamp"));

        await trade.StartChestDepositAsync(1, CHEST, WiredChestKind.Furni, 1000, Ct);
        await trade.AddItemsAsync([20], Ct);

        fakes
            .Sent<WiredTradeTransactionNotificationMessageComposer>(SendRoute.Direct)
            .Should()
            .BeEmpty();
        fakes
            .Sent<WiredTradeItemsUpdateMessageComposer>(SendRoute.Direct)
            .Last()
            .FirstItems.Should()
            .ContainSingle();
    }

    [Fact]
    public async Task A_furni_chest_trade_does_not_take_credit_furni()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        fakes.Handlers["GetItemSnapshotsAsync"] = _ => Task.FromResult(Offer("CF_10_goldbar"));

        await trade.StartChestDepositAsync(1, CHEST, WiredChestKind.Furni, 1000, Ct);
        await trade.AddItemsAsync([20], Ct);

        fakes
            .Sent<WiredTradeTransactionNotificationMessageComposer>(SendRoute.Direct)
            .Should()
            .ContainSingle(x => x.Error == WiredTradeErrorType.InvalidItem);
        fakes
            .Sent<WiredTradeItemsUpdateMessageComposer>(SendRoute.Direct)
            .Last()
            .FirstItems.Should()
            .BeEmpty();
    }

    [Fact]
    public async Task A_deposit_offer_stops_at_the_chests_free_capacity()
    {
        // Habbo's wired_transactions.notification.trade_error.9: "Exceeds the chest's capacity".
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        fakes.Handlers["GetItemSnapshotsAsync"] = _ => Task.FromResult(Offer("chair", 20, 21, 22));

        await trade.StartChestDepositAsync(1, CHEST, WiredChestKind.Furni, 2, Ct);
        await trade.AddItemsAsync([20, 21, 22], Ct);

        fakes
            .Sent<WiredTradeTransactionNotificationMessageComposer>(SendRoute.Direct)
            .Should()
            .ContainSingle(x => x.Error == WiredTradeErrorType.ExceedsChestCapacity);
        fakes
            .Sent<WiredTradeItemsUpdateMessageComposer>(SendRoute.Direct)
            .Last()
            .FirstItems.Should()
            .HaveCount(2);
    }

    [Fact]
    public async Task A_credit_chest_deposit_offer_counts_the_credits_against_its_free_capacity()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        fakes.Handlers["GetItemSnapshotsAsync"] = _ =>
            Task.FromResult(Offer("CF_10_goldbar", 20, 21));

        await trade.StartChestDepositAsync(1, CHEST, WiredChestKind.Coins, 15, Ct);
        await trade.AddItemsAsync([20, 21], Ct);

        fakes
            .Sent<WiredTradeTransactionNotificationMessageComposer>(SendRoute.Direct)
            .Should()
            .ContainSingle(x => x.Error == WiredTradeErrorType.ExceedsChestCapacity);
        fakes
            .Sent<WiredTradeItemsUpdateMessageComposer>(SendRoute.Direct)
            .Last()
            .FirstItems.Should()
            .ContainSingle();
    }

    [Fact]
    public async Task A_trade_is_deposited_only_after_it_was_accepted_and_confirmed()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        fakes.Handlers["GetItemSnapshotsAsync"] = _ => Task.FromResult(Offer("chair"));
        fakes.Handlers[nameof(IRoomGrainDeposit.DepositIntoWiredChestAsync)] = _ =>
            Task.FromResult(
                new WiredChestMoveResultSnapshot
                {
                    Failure = null,
                    TransactionId = 1,
                    Coins = 0,
                    Items = [],
                    Summary = WiredChestSummarySnapshot.Empty,
                }
            );

        await trade.StartChestDepositAsync(1, CHEST, WiredChestKind.Furni, 1000, Ct);
        await trade.AddItemsAsync([20], Ct);

        await trade.ConfirmAsync(isFinalConfirm: false, Ct);
        fakes.Log.Of(nameof(IRoomGrainDeposit.DepositIntoWiredChestAsync)).Should().BeEmpty();

        await trade.ConfirmAsync(isFinalConfirm: true, Ct);

        var deposit = fakes.Log.Of(nameof(IRoomGrainDeposit.DepositIntoWiredChestAsync)).Single();
        ((ImmutableArray<RoomObjectId>)deposit.Args[2]!).Should().Equal((RoomObjectId)20);
        fakes.Sent<WiredTradeCompletedMessageComposer>(SendRoute.Direct).Should().ContainSingle();
    }

    [Fact]
    public async Task A_deposit_confirmed_before_it_was_accepted_is_cancelled_as_invalid()
    {
        var fakes = new Fakes();
        var trade = TradeGrain(fakes);
        fakes.Handlers["GetItemSnapshotsAsync"] = _ => Task.FromResult(Offer("chair"));

        await trade.StartChestDepositAsync(1, CHEST, WiredChestKind.Furni, 1000, Ct);
        await trade.AddItemsAsync([20], Ct);
        await trade.ConfirmAsync(isFinalConfirm: true, Ct);

        fakes
            .Sent<WiredTradeCancelledMessageComposer>(SendRoute.Direct)
            .Should()
            .ContainSingle(x => x.FailureType == WiredTransactionFailureType.Invalid);

        // The trade is over: what was offered stays in the inventory.
        await trade.ConfirmAsync(isFinalConfirm: false, Ct);
        await trade.ConfirmAsync(isFinalConfirm: true, Ct);
        fakes.Log.Of(nameof(IRoomGrainDeposit.DepositIntoWiredChestAsync)).Should().BeEmpty();
    }

    /// <summary>Names the room grain method the trade grain calls; nameof needs a type.</summary>
    private interface IRoomGrainDeposit
    {
        public Task DepositIntoWiredChestAsync();
    }

    private static IWiredTradeGrain TradeGrain(Fakes fakes) =>
        (IWiredTradeGrain)GrainHarness.Create<WiredTradeGrain>(fakes, playerId: GUEST);

    private static ImmutableArray<FurnitureItemSnapshot> Offer(string name, params int[] itemIds) =>
        [.. (itemIds.Length > 0 ? itemIds : [20]).Select(id => Item(name, id))];

    private static FurnitureItemSnapshot Item(string name, int itemId) =>
        new FurnitureItemSnapshot
        {
            ItemId = itemId,
            SpriteId = 20,
            OwnerId = GUEST,
            OwnerName = "guest",
            Definition = new FurnitureDefinitionSnapshot
            {
                Id = 20,
                SpriteId = 20,
                Name = name,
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

    private static void AddPlayer(RoomHarness room, int playerId)
    {
        room.AddPlayer(playerId);
        room.Fakes.Handlers["get_Name"] = call =>
            call.Interface == typeof(IRoomPlayer) && call.Key is int id
                ? $"player{id}"
                : Fakes.NotHandled;
    }

    private static void StubSummary(RoomHarness room) =>
        room.Fakes.Handlers[nameof(IWiredChestGrain.GetSummaryAsync)] = _ =>
            Task.FromResult(WiredChestSummarySnapshot.Empty);

    private static SetChestPreferencesInteraction Preferences(
        WiredChestPreviewMode previewMode,
        int previewAmount,
        bool wired
    ) =>
        new()
        {
            Name = "chest",
            Description = "",
            EveryoneCanOpen = false,
            EveryoneCanDonate = false,
            StateMode = default,
            PreviewMode = previewMode,
            PreviewAmount = previewAmount,
            WiredEnabled = wired,
        };

    private static (RoomHarness Room, FurnitureWiredChestLogic Chest) CreateRoomWithChest(
        bool coins = false
    )
    {
        var room = new RoomHarness();

        // The chest tells the room when its stuff data changes.
        room.Room._roomOutbound = room.Fakes.Create<IAsyncStream<RoomOutboundSnapshot>>(
            "room-stream"
        );

        var item = coins ? CreateCoinChest(room, CHEST, 2) : CreateChest(room, CHEST, 2);

        room.AddToRoom(item);

        return (room, (FurnitureWiredChestLogic)item.Logic);
    }

    private static RoomFloorItem CreateChest(RoomHarness room, int id, int x) =>
        room.CreateFloorItem(
            id,
            x,
            2,
            Altitude.Zero,
            name: "wf_storage_furni1",
            logic: "wired_chest_furni",
            createLogic: (stuffDataFactory, ctx) =>
                new FurnitureWiredFurniChestLogic(stuffDataFactory, ctx)
        );

    private sealed class BadIsUncleanFilter : IWordFilter
    {
        public string Replacement => "bobba";

        public string Filter(string text) => text.Replace("bad", Replacement);

        public string Filter(string text, IReadOnlySet<string> extraWords) => Filter(text);

        public bool IsClean(string text) => !text.Contains("bad");

        public Task ReloadAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private static RoomFloorItem CreateCoinChest(RoomHarness room, int id, int x) =>
        room.CreateFloorItem(
            id,
            x,
            2,
            Altitude.Zero,
            name: "wf_storage_coins1",
            logic: "wired_chest_coins",
            createLogic: (stuffDataFactory, ctx) =>
                new FurnitureWiredCoinsChestLogic(stuffDataFactory, ctx)
        );
}
