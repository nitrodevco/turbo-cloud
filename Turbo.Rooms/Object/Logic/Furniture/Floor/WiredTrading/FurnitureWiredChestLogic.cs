using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.StuffData;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Vault;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Vault.Enums;
using Turbo.Primitives.WiredTrading;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Grains;
using Turbo.Primitives.WiredTrading.Snapshots;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.WiredTrading;

/// <summary>
/// A wired chest: furni that holds furni or credits. Its contents are its grain's
/// (<see cref="IWiredChestGrain"/>); this logic keeps the settings in map stuff data under the
/// keys the client reads (<see cref="WiredChestData"/>), decides who may do what, and mirrors
/// the contents' counts and preview into the stuff data and into <see cref="Summary"/>, which
/// wired conditions read without waiting.
/// <para>
/// Who may do what follows the client's rules (<c>wiredchests.lock_info.*</c>): the chest's
/// owner may always; on a wired chest, players with wired modification rights may too while it
/// is unlocked; anyone may donate when the owner allows it. Both owners may lock, only the
/// chest's owner unlocks, and a chest is locked whenever it is placed.
/// </para>
/// </summary>
public abstract class FurnitureWiredChestLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    private int _viewerCount;
    private int _announcedState;

    protected override StuffDataType _stuffDataType => StuffDataType.MapKey;

    public abstract WiredChestKind Kind { get; }

    /// <summary>The contents as last told by the chest's grain.</summary>
    public WiredChestSummarySnapshot Summary { get; private set; } =
        WiredChestSummarySnapshot.Empty;

    public bool IsLocked => Flag(WiredChestData.LOCKED);

    public bool IsWiredEnabled => Flag(WiredChestData.IS_WIRED_ENABLED);

    /// <summary>
    /// Whether the chest stands open (<c>~chest.is_open</c>), be it for a player looking inside,
    /// by its appearance setting or toggled by wired.
    /// </summary>
    public bool IsOpen => GetState() == WiredChestData.OPEN_STATE;

    /// <summary>
    /// The items the chest shows above itself, which "previewed items only" scans: its preview
    /// while it stands open, and none while it is closed (official client capture 2026-12-25,
    /// qlab-ctx53: opened by its window, a double-click and Toggle Furni State alike).
    /// </summary>
    public ImmutableArray<ChestItemTypeSnapshot> ShownItems => IsOpen ? Summary.Preview : [];

    /// <summary>The owner's "everyone can open the chest".</summary>
    public bool EveryoneCanOpen => Flag(WiredChestData.EVERYONE_CAN_OPEN);

    /// <summary>The owner's "everyone can donate to the chest" (<c>~chest.is_donatable</c>).</summary>
    public bool EveryoneCanDonate => Flag(WiredChestData.EVERYONE_CAN_DONATE);

    /// <summary>What is in it (<c>~chest.available_amount</c>): credits in a credit chest, items in a furni chest.</summary>
    public int AvailableAmount => Kind == WiredChestKind.Coins ? Summary.Coins : Summary.ItemCount;

    /// <summary>Whether wired may take from or put into this chest right now.</summary>
    public bool IsUsableByWired => IsWiredEnabled && !IsLocked;

    public bool IsStarter =>
        _ctx.Definition.Name.Contains(
            WiredChestConfig.StarterInfix,
            StringComparison.OrdinalIgnoreCase
        );

    /// <summary>How full the owner lets the chest get, within what its level allows.</summary>
    public int Capacity =>
        Math.Min(Summary.MaxCapacity, Number(WiredChestData.CAPACITY, Summary.MaxCapacity));

    public WiredChestSettingsSnapshot Settings =>
        new()
        {
            Kind = Kind,
            OwnerId = _ctx.RoomObject.OwnerId,
            RoomId = _ctx.RoomId,
            IsStarter = IsStarter,
            PreviewMode = (WiredChestPreviewMode)Number(WiredChestData.PREVIEW_MODE, 0),
            PreviewAmount = Number(WiredChestData.PREVIEW_AMOUNT, 1),
        };

    private IWiredChestGrain Chest => GrainFactory.GetWiredChestGrain(_ctx.ObjectId);

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Everybody;

    public override async Task OnAttachAsync(CancellationToken ct)
    {
        _announcedState = GetState();

        await base.OnAttachAsync(ct);

        try
        {
            await ApplySummaryAsync(await Chest.GetSummaryAsync(Settings, ct), refresh: false);
        }
        catch (Exception ex)
        {
            // The chest still stands and opens; its counts show once its grain answers.
            Logger.LogError(
                ex,
                "Failed to read wired chest {ChestId} in room {RoomId}",
                _ctx.ObjectId,
                _ctx.RoomId
            );
        }
    }

    public override async Task OnPlaceAsync(ActionContext ctx, CancellationToken ct)
    {
        await SetMapDataAsync(
            new Dictionary<string, string> { [WiredChestData.LOCKED] = WiredChestData.TRUE },
            refresh: true
        );

        await base.OnPlaceAsync(ctx, ct);
    }

    /// <summary>
    /// The chest's state is whether it stands open: "Furni State Is Changed" fires as it opens and
    /// closes, and not when what it holds or a setting changes, though all are its stuff data
    /// (official client capture 2026-12-25, qlab-ctx54).
    /// </summary>
    public override Task OnStateChangedAsync(CancellationToken ct)
    {
        var state = GetState();

        if (state == _announcedState)
            return Task.CompletedTask;

        _announcedState = state;

        return base.OnStateChangedAsync(ct);
    }

    /// <summary>What the chest shows goes with its state, in the one update Habbo sends.</summary>
    public override Task SetStateAsync(int state, bool refresh = true)
    {
        if (StuffData is IMapStuffData map)
            map.Data[WiredChestData.VISUALS] =
                state == WiredChestData.OPEN_STATE
                    ? WiredChestData.FormatVisuals(Summary.Preview)
                    : string.Empty;

        return base.SetStateAsync(state, refresh);
    }

    /// <summary>A double-click opens the window, for whoever may look inside.</summary>
    public override async Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (!await CanOpenAsync(ctx))
            return;

        await GrainFactory.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new OpenChestMessageComposer { ChestId = _ctx.ObjectId },
            ct
        );
    }

    public override async Task<bool> OnInteractAsync(
        ActionContext ctx,
        FurnitureInteraction interaction,
        CancellationToken ct
    )
    {
        switch (interaction)
        {
            case OpenChestInteraction:
                if (!await CanOpenAsync(ctx))
                    return Reject(ctx, interaction, "may not look inside");

                await WiredChestSystem.CloseOtherChestsAsync(ctx.PlayerId, this, ct);
                await SetViewerCountAsync(await Chest.OpenAsync(Settings, ctx.PlayerId, ct));

                return true;
            case CloseChestInteraction:
                await SetViewerCountAsync(await Chest.CloseAsync(ctx.PlayerId, ct));

                return true;
            case StartChestDepositInteraction:
                if (!await CanDepositAsync(ctx))
                    return Reject(ctx, interaction, "may not deposit");

                // Habbo answers a player who may not trade with 8 and opens no window
                // (official client capture 2026-10-24, the chest's owner without the pass, 2 of 2).
                if (!await WiredTransactionSystem.MayTradeAsync(ctx.PlayerId, true, ct))
                {
                    WiredTransactionSystem.TellFailure(
                        ctx.PlayerId,
                        WiredTransactionFailureType.UserCantTrade
                    );

                    return false;
                }

                // A chest with no room at all opens no window either, whatever its kind (official
                // client capture 2026-12-25, qlab-ctx69 and ctx70).
                if (FreeCapacity <= 0)
                {
                    WiredTransactionSystem.TellFailure(
                        ctx.PlayerId,
                        WiredTransactionFailureType.ExceedsCapacity
                    );

                    return false;
                }

                // A tell: the trade grain awaits this room when the deposit is confirmed.
                GrainFactory
                    .GetWiredTradeGrain(ctx.PlayerId)
                    .StartChestDepositAsync(_ctx.RoomId, _ctx.ObjectId, Kind, FreeCapacity, ct)
                    .LogAndForget(
                        Logger,
                        "start a deposit into wired chest {ChestId}",
                        _ctx.ObjectId
                    );

                return true;
            case WithdrawFromChestInteraction withdraw:
                return await WithdrawAsync(ctx, withdraw, ct);
            case SetChestOptionsInteraction options:
                return await SetOptionsAsync(ctx, options);
            case SetChestPreferencesInteraction preferences:
                return await SetPreferencesAsync(ctx, preferences, ct);
            case SetChestNotificationPreferencesInteraction notifications:
                return await SetNotificationPreferencesAsync(ctx, notifications, ct);
            case UpgradeChestInteraction upgrade:
                return await UpgradeAsync(ctx, upgrade, ct);
            default:
                return false;
        }
    }

    /// <summary>
    /// Puts a player's offered items in, at the end of their trade with the chest. The rules are
    /// checked again here: the trade only held snapshots, and the room or the chest may have
    /// changed while it was open.
    /// </summary>
    public async Task<WiredChestMoveResultSnapshot> DepositAsync(
        ActionContext ctx,
        ImmutableArray<RoomObjectId> itemIds,
        CancellationToken ct
    )
    {
        if (!AvatarModule.TryGetPlayer(ctx.PlayerId, out var player))
            return WiredChestMoveResultSnapshot.Failed(
                WiredTransactionFailureType.ChestNotInRoom,
                Summary
            );

        if (!await CanDepositAsync(ctx))
            return WiredChestMoveResultSnapshot.Failed(
                WiredTransactionFailureType.NoOrLockedChests,
                Summary
            );

        return await TakePaymentAsync(
            ctx.PlayerId,
            player.Name,
            itemIds,
            WiredTransactionType.Manual,
            string.Empty,
            ct
        );
    }

    /// <summary>
    /// Wired giving from this chest to a player (the give-from-chest boxes). The box has checked
    /// <see cref="IsUsableByWired"/>; the grain checks what there is to give. Credits go to the
    /// receiver's earnings under <paramref name="earningsCategory"/>, or the purse when null.
    /// </summary>
    public async Task<WiredChestMoveResultSnapshot> GiveAsync(
        PlayerId receiverId,
        string receiverName,
        int? amount,
        ChestItemTypeSnapshot? itemType,
        WiredChestIterationMode order,
        WiredTransactionType type,
        string definitionInfo,
        WiredEarningsCategory? earningsCategory,
        bool fromHold,
        CancellationToken ct
    )
    {
        var before = AvailableAmount;
        var result = await MoveAsync(
            () =>
                Chest.WithdrawAsync(
                    new WiredChestWithdrawRequest
                    {
                        Chest = Settings,
                        ReceiverId = receiverId,
                        ReceiverName = receiverName,
                        Amount = amount,
                        ItemType = itemType,
                        Order = order,
                        Type = type,
                        DefinitionInfo = definitionInfo,
                        EarningsCategory = (VaultRewardCategoryType?)earningsCategory,
                        FromHold = fromHold,
                    },
                    ct
                ),
            "give"
        );

        NotifyOwner(result, before, deposit: false, type, receiverId, receiverName);

        return result;
    }

    /// <summary>
    /// A player's payment to a contract going into this chest. The contract's box checked the
    /// chest may be used by wired; the player's own rights do not matter here.
    /// </summary>
    public async Task<WiredChestMoveResultSnapshot> TakePaymentAsync(
        PlayerId depositorId,
        string depositorName,
        ImmutableArray<RoomObjectId> itemIds,
        WiredTransactionType type,
        string definitionInfo,
        CancellationToken ct
    )
    {
        var before = AvailableAmount;
        var result = await MoveAsync(
            () =>
                Chest.DepositAsync(
                    new WiredChestDepositRequest
                    {
                        Chest = Settings,
                        DepositorId = depositorId,
                        DepositorName = depositorName,
                        ItemIds = itemIds,
                        Capacity = Capacity,
                        Type = type,
                        DefinitionInfo = definitionInfo,
                    },
                    ct
                ),
            "take a payment"
        );

        NotifyOwner(result, before, deposit: true, type, depositorId, depositorName);

        return result;
    }

    /// <summary>
    /// Gives a payment this chest just took back to the player who made it, because the rest of
    /// their transaction failed: the newest <paramref name="amount"/> furni it holds, which are
    /// the ones the payment put in (nothing else moves a chest while the room carries a
    /// transaction out), or that many credits to their purse (the credit furni they paid with
    /// were spent as they went in). The owner is not told: to them nothing happened.
    /// </summary>
    public Task<WiredChestMoveResultSnapshot> ReturnPaymentAsync(
        PlayerId payerId,
        string payerName,
        int amount,
        WiredTransactionType type,
        string definitionInfo,
        CancellationToken ct
    ) =>
        MoveAsync(
            () =>
                Chest.WithdrawAsync(
                    new WiredChestWithdrawRequest
                    {
                        Chest = Settings,
                        ReceiverId = payerId,
                        ReceiverName = payerName,
                        Amount = amount,
                        ItemType = null,
                        Order = WiredChestIterationMode.LastInFirstOut,
                        Type = type,
                        DefinitionInfo = definitionInfo,
                    },
                    ct
                ),
            "return a payment"
        );

    /// <summary>
    /// Carries a move out and mirrors what the chest holds afterwards, whatever happened. A
    /// call that throws (a timeout, a database that is down) is a move that failed, not one
    /// that leaves this room counting what the chest held before: the count is read again, and
    /// the caller gets a failure it can act on instead of an exception.
    /// </summary>
    private async Task<WiredChestMoveResultSnapshot> MoveAsync(
        Func<Task<WiredChestMoveResultSnapshot>> move,
        string what
    )
    {
        WiredChestMoveResultSnapshot result;

        try
        {
            result = await move();
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Wired chest {ChestId} in room {RoomId} could not {What}; reading what it holds now",
                _ctx.ObjectId,
                _roomGrain.RoomId,
                what
            );

            result = WiredChestMoveResultSnapshot.Failed(
                WiredTransactionFailureType.InternalError,
                await ReadSummaryAsync()
            );
        }

        await ApplySummaryAsync(result.Summary, refresh: true);

        return result;
    }

    /// <summary>What the chest holds as its grain counts it; the last known count when it cannot say.</summary>
    private async Task<WiredChestSummarySnapshot> ReadSummaryAsync()
    {
        try
        {
            return await Chest.GetSummaryAsync(Settings, CancellationToken.None);
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Wired chest {ChestId} in room {RoomId} could not say what it holds",
                _ctx.ObjectId,
                _roomGrain.RoomId
            );

            return Summary;
        }
    }

    /// <summary>
    /// After a payment into a full chest went through, everything the chest holds past its
    /// capacity, newest first, goes to the chest's owner, who is told "You received some
    /// credits/items from a full Wired Chest!" (<c>wired_chests.earnings</c>). Items already in
    /// the chest count: one paid into a chest holding 2 at capacity 1 gave the owner the paid item
    /// and the newest earlier one, the oldest stayed; at capacity 0 holding 1, both came back;
    /// exactly full, the paid one (official client capture 2026-10-25, wired matrix action.47.B6
    /// to B6d, 4/4). Credits wait in the owner's earnings under Wired chests: two paid into a
    /// chest holding 1 at capacity 1, and one at capacity 0 (2026-12-25, qlab-ctx69 and ctx70).
    /// </summary>
    public async Task<bool> OverflowToOwnerAsync(
        WiredTransactionType type,
        string definitionInfo,
        CancellationToken ct
    )
    {
        var excess = AvailableAmount - Capacity;

        if (excess <= 0)
            return false;

        var ownerId = _ctx.RoomObject.OwnerId;
        var result = await MoveAsync(
            () =>
                Chest.WithdrawAsync(
                    new WiredChestWithdrawRequest
                    {
                        Chest = Settings,
                        ReceiverId = ownerId,
                        ReceiverName = _ctx.RoomObject.OwnerName,
                        Amount = excess,
                        ItemType = null,
                        Order = WiredChestIterationMode.LastInFirstOut,
                        Type = type,
                        DefinitionInfo = definitionInfo,
                        EarningsCategory = VaultRewardCategoryType.WiredChest,
                    },
                    ct
                ),
            "pass its overflow to its owner"
        );

        if (!result.Succeeded)
            return false;

        if (WiredChestConfig.NotificationsEnabled)
            WiredChestSystem.TellOwner(
                ownerId,
                WiredChestNotices.EARNINGS,
                ImmutableDictionary<string, string>.Empty
            );

        return true;
    }

    /// <summary>How much more the chest takes before it is full: items, or credits.</summary>
    public int FreeCapacity => Math.Max(0, Capacity - AvailableAmount);

    /// <summary>Locks or unlocks from the wired menu, which acts on many chests at once.</summary>
    public Task SetLockedAsync(bool locked) =>
        IsLocked == locked
            ? Task.CompletedTask
            : SetMapDataAsync(
                new Dictionary<string, string>
                {
                    [WiredChestData.LOCKED] = WiredChestData.Flag(locked),
                },
                refresh: true
            );

    public bool AutoLocks => Flag(WiredChestData.AUTO_LOCK);

    /// <summary>A player who had the window open left the room, or opened another chest.</summary>
    public async Task ForgetViewerAsync(PlayerId playerId, CancellationToken ct)
    {
        if (_viewerCount == 0)
            return;

        await SetViewerCountAsync(await Chest.CloseAsync(playerId, ct));
    }

    private async Task<bool> WithdrawAsync(
        ActionContext ctx,
        WithdrawFromChestInteraction withdraw,
        CancellationToken ct
    )
    {
        if (!await CanWithdrawAsync(ctx))
            return Reject(ctx, withdraw, "may not withdraw");

        if (!AvatarModule.TryGetPlayer(ctx.PlayerId, out var player))
            return Reject(ctx, withdraw, "not in the room");

        var result = await GiveAsync(
            ctx.PlayerId,
            player.Name,
            withdraw.Amount,
            withdraw.ItemType,
            WiredChestIterationMode.FirstInFirstOut,
            WiredTransactionType.Manual,
            string.Empty,
            earningsCategory: null,
            fromHold: false,
            ct
        );

        // From an empty chest the user is told 10 and the room counts the failure, as when wired
        // finds nothing to give (official client capture 2026-12-25, qlab-ctx64).
        if (result.Failure is { } failure)
        {
            WiredTransactionSystem.TellFailure(ctx.PlayerId, failure);

            return false;
        }

        await GrainFactory.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new WiredTransactionSuccessMessageComposer
            {
                Contents = new()
                {
                    Type = WiredTransactionSuccessType.Withdraw,
                    RewardContents = null,
                    RewardText = null,
                    OpenByDefault = false,
                },
            },
            ct
        );

        return true;
    }

    private async Task<bool> SetOptionsAsync(ActionContext ctx, SetChestOptionsInteraction options)
    {
        if (!IsItemOwner(ctx))
        {
            // Besides the chest's owner, the room's owner may lock it, and nothing else
            // ("Both the room owner and chest owner can lock chests. Only the chest owner can
            // unlock chests.", wiredchests.lock_info.rule_6; the window enables the checkbox for
            // those two alone, habbo-js WiredChestWrapperView). A player the owner lets modify
            // wired may use an unlocked chest and not lock it.
            if (!options.Locked || IsLocked || !await SecurityModule.GetIsRoomOwnerAsync(ctx))
                return Reject(ctx, options, "only the chest's owner changes this");

            await SetLockedAsync(true);

            return true;
        }

        var changes = new Dictionary<string, string>
        {
            [WiredChestData.LOCKED] = WiredChestData.Flag(options.Locked || !IsWiredEnabled),
            [WiredChestData.AUTO_LOCK] = WiredChestData.Flag(options.AutoLock),
        };

        // A chest that is no wired chest stays locked and keeps its capacity: its window has
        // neither, and Habbo answered the owner's unlock and a capacity of 100 and of 25000 with
        // the chest unchanged, while it took the auto-lock (official client capture 2026-12-25,
        // qlab-ctx52, ctx53 and ctx66).
        if (IsWiredEnabled)
            changes[WiredChestData.CAPACITY] = Format(
                Math.Clamp(options.Capacity, 0, Summary.MaxCapacity)
            );

        await SetMapDataAsync(changes, refresh: true);

        return true;
    }

    private async Task<bool> SetPreferencesAsync(
        ActionContext ctx,
        SetChestPreferencesInteraction preferences,
        CancellationToken ct
    )
    {
        var config = WiredChestConfig;

        if (!IsItemOwner(ctx))
            return Reject(ctx, preferences, "not the chest's owner");

        if (
            preferences.Name.Length > config.NameMaxLength
            || preferences.Description.Length > config.DescriptionMaxLength
        )
            return Reject(ctx, preferences, "name or description too long");

        if (config.RefuseUnacceptableText && UnacceptableTextError(preferences) is { } errorKey)
        {
            // The client shows it as "Update failed" over the settings, which stay open: they
            // close on the success message only (ChestSettingsUI.as:127-132).
            await GrainFactory.SendComposerToPlayerAsync(
                ctx.PlayerId,
                new WiredValidationErrorEventMessageComposer
                {
                    LocalizationKey = errorKey,
                    Parameters = [],
                },
                ct
            );

            return Reject(ctx, preferences, "name or description not allowed");
        }

        // Flash only fills the preview dropdowns for a furni chest: a coin chest sends them unset
        // (-1 or 0), and so does a furni chest whose amount was never picked. Keep what is stored.
        var previewMode =
            Kind == WiredChestKind.Furni ? preferences.PreviewMode : Settings.PreviewMode;
        var previewAmount =
            Kind == WiredChestKind.Furni && preferences.PreviewAmount >= 1
                ? preferences.PreviewAmount
                : Settings.PreviewAmount;

        if (
            !Enum.IsDefined(preferences.StateMode)
            || !Enum.IsDefined(previewMode)
            || previewAmount < 1
            || previewAmount > config.MaxPreviewItems
        )
            return Reject(ctx, preferences, "unknown appearance setting");

        // Becoming a wired chest cannot be undone, and a starter chest never becomes one.
        if (preferences.WiredEnabled && !IsWiredEnabled && IsStarter)
            return Reject(ctx, preferences, "a starter chest cannot become a wired chest");

        await SetMapDataAsync(
            new Dictionary<string, string>
            {
                [WiredChestData.NAME] = WordFilter.FilterAndTruncate(
                    preferences.Name,
                    config.NameMaxLength
                ),
                [WiredChestData.DESCRIPTION] = WordFilter.FilterAndTruncate(
                    preferences.Description,
                    config.DescriptionMaxLength
                ),
                [WiredChestData.EVERYONE_CAN_OPEN] = WiredChestData.Flag(
                    preferences.EveryoneCanOpen
                ),
                [WiredChestData.EVERYONE_CAN_DONATE] = WiredChestData.Flag(
                    preferences.EveryoneCanDonate
                ),
                [WiredChestData.STATE_CONTROL_MODE] = Format((int)preferences.StateMode),
                [WiredChestData.PREVIEW_MODE] = Format((int)previewMode),
                [WiredChestData.PREVIEW_AMOUNT] = Format(previewAmount),
                [WiredChestData.IS_WIRED_ENABLED] = WiredChestData.Flag(
                    IsWiredEnabled || preferences.WiredEnabled
                ),
            },
            refresh: false
        );

        // The preview depends on the settings just saved.
        await ApplySummaryAsync(await Chest.GetSummaryAsync(Settings, ct), refresh: true);
        await GrainFactory.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new ChestPreferencesUpdateSuccessMessageComposer
            {
                ChestId = _ctx.ObjectId,
                IsNotificationPreferences = false,
            },
            ct
        );

        return true;
    }

    private async Task<bool> SetNotificationPreferencesAsync(
        ActionContext ctx,
        SetChestNotificationPreferencesInteraction notifications,
        CancellationToken ct
    )
    {
        if (!IsItemOwner(ctx))
            return Reject(ctx, notifications, "not the chest's owner");

        if (!Enum.IsDefined(notifications.NotifyMode))
            return Reject(ctx, notifications, "unknown notify mode");

        await SetMapDataAsync(
            new Dictionary<string, string>
            {
                [WiredChestData.NOTIFY_MODE] = Format((int)notifications.NotifyMode),
                [WiredChestData.NOTIFICATION_CHEST_FULL] = WiredChestData.Flag(
                    notifications.OnChestFull
                ),
                [WiredChestData.NOTIFICATION_DONATION] = WiredChestData.Flag(
                    notifications.OnDonation
                ),
                [WiredChestData.NOTIFICATION_SOMEONE_WITHDRAWS] = WiredChestData.Flag(
                    notifications.OnWithdraw
                ),
                [WiredChestData.NOTIFICATION_CHEST_EMPTY] = WiredChestData.Flag(
                    notifications.OnChestEmpty
                ),
                [WiredChestData.NOTIFICATION_WIRED_TRANSACTION] = WiredChestData.Flag(
                    notifications.OnWiredTransaction
                ),
            },
            refresh: true
        );

        await GrainFactory.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new ChestPreferencesUpdateSuccessMessageComposer
            {
                ChestId = _ctx.ObjectId,
                IsNotificationPreferences = true,
            },
            ct
        );

        return true;
    }

    private async Task<bool> UpgradeAsync(
        ActionContext ctx,
        UpgradeChestInteraction upgrade,
        CancellationToken ct
    )
    {
        var (result, summary) = await Chest.UpgradeAsync(
            Settings,
            ctx.PlayerId,
            upgrade.Upgrades,
            ct
        );

        await ApplySummaryAsync(summary, refresh: true);
        await GrainFactory.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new UpgradeChestResultMessageComposer { ChestId = _ctx.ObjectId, Result = result },
            ct
        );

        return result == UpgradeChestResultType.Success;
    }

    /// <summary>The owner, and on a wired chest whoever may modify wired here.</summary>
    private async Task<bool> CanEditAsync(ActionContext ctx)
    {
        if (IsItemOwner(ctx))
            return true;

        if (!IsWiredEnabled)
            return false;

        var (canModify, _) = WiredSystem.GetPermissions(
            await SecurityModule.GetControllerLevelAsync(ctx)
        );

        return canModify;
    }

    private async Task<bool> CanOpenAsync(ActionContext ctx)
    {
        if (IsItemOwner(ctx) || EveryoneCanOpen)
            return true;

        var (_, canRead) = WiredSystem.GetPermissions(
            await SecurityModule.GetControllerLevelAsync(ctx)
        );

        return canRead;
    }

    private async Task<bool> CanWithdrawAsync(ActionContext ctx) =>
        (IsItemOwner(ctx) || !IsLocked) && await CanEditAsync(ctx);

    private async Task<bool> CanDepositAsync(ActionContext ctx) =>
        EveryoneCanDonate || await CanWithdrawAsync(ctx);

    private Task SetViewerCountAsync(int viewerCount)
    {
        _viewerCount = viewerCount;

        return ApplyStateAsync();
    }

    /// <summary>Draws the chest open or closed as its state mode says.</summary>
    private Task ApplyStateAsync()
    {
        int? state = (WiredChestStateMode)Number(WiredChestData.STATE_CONTROL_MODE, 0) switch
        {
            WiredChestStateMode.OpenWhenViewed => _viewerCount > 0
                ? WiredChestData.OPEN_STATE
                : WiredChestData.CLOSED_STATE,
            WiredChestStateMode.AlwaysOpen => WiredChestData.OPEN_STATE,
            WiredChestStateMode.AlwaysClosed => WiredChestData.CLOSED_STATE,
            _ => null,
        };

        return state is { } value && value != GetState()
            ? SetStateAsync(value)
            : Task.CompletedTask;
    }

    /// <summary>Mirrors what the chest holds into the stuff data the client draws from.</summary>
    private async Task ApplySummaryAsync(WiredChestSummarySnapshot summary, bool refresh)
    {
        Summary = summary;

        var entries = new Dictionary<string, string>
        {
            [WiredChestData.CONTENTS_COUNT] = Format(AvailableAmount),
            [WiredChestData.CAPACITY_LEVEL] = Format(summary.CapacityLevel),
            [WiredChestData.VISUALS] = WiredChestData.FormatVisuals(ShownItems),
        };

        if (StuffData is IMapStuffData map && map.ValueOf(WiredChestData.CAPACITY).Length == 0)
            entries[WiredChestData.CAPACITY] = Format(summary.MaxCapacity);

        if (Changes(entries))
            await SetMapDataAsync(entries, refresh);

        await ApplyStateAsync();
    }

    /// <summary>
    /// Tells the chest's owner what a move did, as they asked in its notification settings
    /// (<see cref="WiredChestNotices"/>): only what they ticked, only on a wired chest for the
    /// wired-only kinds, and with "Only when I am not in the room" only while they are not in it.
    /// An offline owner gets it at their next login.
    /// </summary>
    private void NotifyOwner(
        WiredChestMoveResultSnapshot result,
        int amountBefore,
        bool deposit,
        WiredTransactionType type,
        PlayerId actorId,
        string actorName
    )
    {
        if (!result.Succeeded || !WiredChestConfig.NotificationsEnabled)
            return;

        var ownerId = _ctx.RoomObject.OwnerId;

        if (
            (WiredChestNotifyMode)Number(WiredChestData.NOTIFY_MODE, 0)
                == WiredChestNotifyMode.OnlyWhenNotInRoom
            && AvatarModule.TryGetPlayer(ownerId, out _)
        )
            return;

        var kinds = WiredChestNotices.For(
            deposit,
            type,
            byOwner: actorId == ownerId,
            amountBefore,
            AvailableAmount,
            Capacity
        );

        foreach (var kind in kinds)
        {
            var (flag, wiredOnly) = WiredChestNotices.PreferenceOf(kind);

            if (!Flag(flag) || (wiredOnly && !IsWiredEnabled))
                continue;

            var parameters = ImmutableDictionary<string, string>.Empty.Add(
                WiredChestNotices.PARAM_CHEST_NAME,
                NoticeName
            );

            if (WiredChestNotices.NamesTheUser(kind))
                parameters = parameters.Add(WiredChestNotices.PARAM_USER_NAME, actorName);

            var link = WiredChestConfig.NotificationLink;

            if (link.Length > 0)
                parameters = parameters.Add(
                    WiredChestNotices.PARAM_LINK,
                    string.Format(CultureInfo.InvariantCulture, link, _ctx.RoomId.Value)
                );

            WiredChestSystem.TellOwner(ownerId, kind, parameters);
        }
    }

    private string ChestName =>
        StuffData is IMapStuffData map ? map.ValueOf(WiredChestData.NAME) : string.Empty;

    /// <summary>The chest's name in a notification: an unnamed one is "your ... Chest", as Habbo's.</summary>
    private string NoticeName =>
        ChestName is { Length: > 0 } name ? name
        : Kind == WiredChestKind.Coins ? WiredChestConfig.UnnamedCreditChestName
        : WiredChestConfig.UnnamedFurniChestName;

    private bool Changes(IReadOnlyDictionary<string, string> entries)
    {
        if (StuffData is not IMapStuffData map)
            return false;

        foreach (var (key, value) in entries)
        {
            if (map.ValueOf(key) != value)
                return true;
        }

        return false;
    }

    private bool Flag(string key) =>
        StuffData is IMapStuffData map && map.ValueOf(key) == WiredChestData.TRUE;

    private int Number(string key, int fallback) =>
        StuffData is IMapStuffData map
        && int.TryParse(
            map.ValueOf(key),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var value
        )
            ? value
            : fallback;

    private static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Habbo's refusal for a name or description the word filter would change
    /// (<c>wiredfurni.error.unacceptable_chest_name</c> "Chest name is not allowed",
    /// <c>unacceptable_chest_desc</c>), or null when both are clean.
    /// </summary>
    private string? UnacceptableTextError(SetChestPreferencesInteraction preferences) =>
        !WordFilter.IsClean(preferences.Name) ? WiredSaveErrors.UNACCEPTABLE_CHEST_NAME
        : !WordFilter.IsClean(preferences.Description) ? WiredSaveErrors.UNACCEPTABLE_CHEST_DESC
        : null;
}
