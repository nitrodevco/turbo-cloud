using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.WiredTrading;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Grains;
using Turbo.Primitives.WiredTrading.Snapshots;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Grains.WiredTrading;

/// <summary>
/// A player's trade with wired: the inventory window in which they offer items, then accept,
/// then confirm. Either a deposit into a chest, or a contract's payment or trade, which is
/// held to the contract's requirements, may time out, and may be cancelled by wired.
/// <para>
/// Nothing is persisted and nothing is reserved; the offer is snapshots, and the room checks
/// and carries out the trade when it is confirmed. Deactivation simply forgets an open trade,
/// whose window the client closes on its own.
/// </para>
/// <para>
/// What a trade gives the player is set aside in the chests while the window is open
/// (<see cref="IWiredChestGrain.HoldAsync"/>), so nothing else wired gives can take it.
/// </para>
/// <para>
/// Awaits the player's inventory, the chests and the room. The room and the chests only tell
/// this grain, so none of them ever waits on another.
/// </para>
/// </summary>
internal sealed class WiredTradeGrain : Grain, IWiredTradeGrain
{
    /// <summary>The layout the trade window draws a plain deposit with.</summary>
    private const string GENERIC_LAYOUT = "generic";

    /// <summary>Kept past a contract's timeout so its timer, not idle collection, ends it.</summary>
    private static readonly TimeSpan TIMEOUT_MARGIN = TimeSpan.FromMinutes(1);

    private readonly WiredChestConfig _config;
    private readonly IGrainFactory _grainFactory;
    private readonly ILogger<IWiredTradeGrain> _logger;

    private readonly WiredTradeLiveState _state;

    private IDisposable? _timeoutTimer;
    private IDisposable? _cancelTimer;

    public WiredTradeGrain(
        IOptions<WiredChestConfig> config,
        IGrainFactory grainFactory,
        ILogger<IWiredTradeGrain> logger
    )
    {
        _config = config.Value;
        _grainFactory = grainFactory;
        _logger = logger;

        _state = new() { PlayerId = this.GetPlayerId() };
    }

    public override async Task OnDeactivateAsync(DeactivationReason reason, CancellationToken ct)
    {
        StopTimers();

        if (_state.Session is { } session)
            await ReleaseHoldsAsync(session, ct);
    }

    public async Task StartChestDepositAsync(
        RoomId roomId,
        RoomObjectId chestId,
        WiredChestKind kind,
        int freeCapacity,
        CancellationToken ct
    )
    {
        // One trade at a time (official client capture 2026-12-25: asked for with a payment open,
        // and with a deposit open). A trade left open in another room, which should have ended
        // when the player left it, gives way instead.
        if (_state.Session is { IsCancelPending: false } open && open.RoomId == roomId)
        {
            await SendAsync([AlreadyTrading()], ct);

            return;
        }

        var replacing = await EndForReplacementAsync(ct);

        _state.Session = new()
        {
            RoomId = roomId,
            TargetId = chestId,
            Kind = kind,
            FreeCapacity = freeCapacity,
        };

        KeepWhileTrading();

        await ReportProgressAsync(_state.Session, ct);

        await SendAsync(
            [
                new WiredTradeInitiateMessageComposer
                {
                    Requirement = new()
                    {
                        Type =
                            kind == WiredChestKind.Coins
                                ? TradeRequirementType.AnyCoins
                                : TradeRequirementType.AnyFurni,
                        YouGetText = string.Empty,
                        LayoutType = GENERIC_LAYOUT,
                        Rules = null,
                    },
                    ShowRequirementsImmediate = false,
                    OverridePreviousTrade = replacing,
                    TimeoutSeconds = 0,
                },
                BuildItemsUpdate(_state.Session),
            ],
            ct
        );
    }

    public async Task StartContractAsync(WiredContractTradeRequest request, CancellationToken ct)
    {
        // One trade at a time; only one wired just cancelled gives way to the next.
        if (_state.Session is { IsCancelPending: false })
        {
            await _grainFactory
                .GetRoomGrain(request.RoomId)
                .ReportWiredTransactionFailedAsync(
                    _state.PlayerId,
                    request.SourceId,
                    WiredTransactionFailureType.AlreadyTrading,
                    ct
                );
            await SendAsync([AlreadyTrading()], ct);

            return;
        }

        var replacing = await EndForReplacementAsync(ct);
        var session = new WiredTradeSession
        {
            RoomId = request.RoomId,
            TargetId = request.SourceId,
            Contract = request,
        };
        var initiate = new WiredTradeInitiateMessageComposer
        {
            Requirement = BuildRequirement(request),
            ShowRequirementsImmediate = true,
            OverridePreviousTrade = replacing,
            TimeoutSeconds = request.TimeoutSeconds,
        };

        // A trade the chests cannot reward opens and closes at once with 6 (official client
        // capture 2026-12-25).
        if (!await HoldRewardAsync(session, ct))
        {
            await ReleaseHoldsAsync(session, ct);
            await SendAsync(
                [
                    initiate,
                    new WiredTradeCancelledMessageComposer
                    {
                        FailureType = WiredTransactionFailureType.InsufficientFunds,
                    },
                ],
                ct
            );
            await _grainFactory
                .GetRoomGrain(request.RoomId)
                .ReportWiredTransactionFailedAsync(
                    _state.PlayerId,
                    request.SourceId,
                    WiredTransactionFailureType.InsufficientFunds,
                    ct
                );

            return;
        }

        _state.Session = session;

        KeepWhileTrading();

        if (request.TimeoutSeconds > 0)
            _timeoutTimer = this.RegisterGrainTimer<object?>(
                static async (self, ct) => await ((WiredTradeGrain)self!).TimeOutAsync(ct),
                this,
                TimeSpan.FromSeconds(request.TimeoutSeconds),
                Timeout.InfiniteTimeSpan
            );

        await ReportProgressAsync(session, ct);

        await SendAsync([initiate, BuildItemsUpdate(session)], ct);
    }

    private static WiredTransactionFailMessageComposer AlreadyTrading() =>
        new() { FailureType = WiredTransactionFailureType.AlreadyTrading };

    public Task CancelByWiredAsync(ImmutableArray<RoomObjectId> sourceIds, CancellationToken ct)
    {
        if (
            _state.Session is not { Contract: { } request } session
            || session.IsCancelPending
            || (!sourceIds.IsDefaultOrEmpty && !sourceIds.Contains(request.SourceId))
        )
            return Task.CompletedTask;

        session.IsCancelPending = true;
        _cancelTimer = this.RegisterGrainTimer<object?>(
            static async (self, ct) => await ((WiredTradeGrain)self!).FinishCancelAsync(ct),
            this,
            TimeSpan.FromMilliseconds(_config.CancelGraceMs),
            Timeout.InfiniteTimeSpan
        );

        return Task.CompletedTask;
    }

    public async Task AddItemsAsync(ImmutableArray<RoomObjectId> itemIds, CancellationToken ct)
    {
        if (_state.Session is not { IsAccepted: false } session || itemIds.IsDefaultOrEmpty)
            return;

        KeepWhileTrading();

        var offered = session.Offer.Select(x => x.ItemId).ToHashSet();
        var wanted = itemIds.Where(id => !offered.Contains(id)).Distinct().ToImmutableArray();

        if (wanted.IsEmpty)
            return;

        var items = await _grainFactory
            .GetInventoryGrain(_state.PlayerId)
            .GetItemSnapshotsAsync(wanted, ct);

        // The trade may have ended or changed while the inventory answered.
        if (!ReferenceEquals(_state.Session, session))
            return;

        WiredTradeErrorType? error =
            items.Length == wanted.Length ? null : WiredTradeErrorType.InvalidItem;
        var before = session.Offer.Count;

        foreach (var item in items)
        {
            if (!Fits(session, item))
            {
                error = WiredTradeErrorType.InvalidItem;

                continue;
            }

            if (
                session.Contract is { } request
                && WiredContractOffers.Refuses(request, session.Offer, item) is { } full
            )
            {
                error = full;

                continue;
            }

            if (session.Offer.Count >= _config.MaxItemsPerDeposit)
            {
                error = WiredTradeErrorType.TooManyItems;

                break;
            }

            if (ExceedsChestCapacity(session, item))
            {
                error = WiredTradeErrorType.ExceedsChestCapacity;

                break;
            }

            session.Offer.Add(item);
        }

        // Nothing came of it: Habbo says why, and leaves the window as it is (official client
        // capture 2026-12-25, qlab-ctx60).
        if (session.Offer.Count == before)
        {
            if (error is { } reason)
                await SendAsync(
                    [new WiredTradeTransactionNotificationMessageComposer { Error = reason }],
                    ct
                );

            return;
        }

        // Met more often than the chests can reward: the offer stays, and cannot be accepted.
        if (!await HoldRewardAsync(session, ct))
            error = WiredTradeErrorType.OutOfFunds;

        await ReportProgressAsync(session, ct);

        List<IComposer> composers = [];

        if (error is { } refused)
            composers.Add(new WiredTradeTransactionNotificationMessageComposer { Error = refused });

        composers.Add(BuildItemsUpdate(session));

        await SendAsync(composers, ct);
    }

    public async Task RemoveItemsAsync(ImmutableArray<RoomObjectId> itemIds, CancellationToken ct)
    {
        if (_state.Session is not { IsAccepted: false } session || itemIds.IsDefaultOrEmpty)
            return;

        KeepWhileTrading();

        var removed = itemIds.ToHashSet();

        // Habbo does not answer when none of them was offered.
        if (session.Offer.RemoveAll(x => removed.Contains(x.ItemId)) == 0)
            return;

        await HoldRewardAsync(session, ct);

        await ReportProgressAsync(session, ct);

        await SendAsync([BuildItemsUpdate(session)], ct);
    }

    public async Task ConfirmAsync(bool isFinalConfirm, CancellationToken ct)
    {
        // Once wired cancelled it there is nothing left to accept.
        if (_state.Session is not { IsCancelPending: false } session)
            return;

        KeepWhileTrading();

        if (!isFinalConfirm)
        {
            session.IsAccepted = true;

            await ReportProgressAsync(session, ct);

            return;
        }

        if (!session.IsAccepted)
        {
            // The client only confirms after accepting; a confirm out of turn is an invalid trade.
            if (_config.CancelUnacceptedConfirm)
            {
                await EndAsync(session, WiredTransactionFailureType.Invalid, ct);

                return;
            }

            _logger.LogWarning(
                "Player {PlayerId} confirmed a wired trade they had not accepted; ignored",
                _state.PlayerId
            );

            return;
        }

        // Habbo takes the first press whatever is offered, and cancels at the second one what
        // could not be accepted: something left over, too little, nothing at all, or more than the
        // chests can reward (official client capture 2026-12-25, qlab-ctx60 to ctx62).
        if (!CanAccept(session))
        {
            await EndAsync(session, WiredTransactionFailureType.Invalid, ct);

            return;
        }

        // The trade ends here whatever the room says; a second confirm finds nothing.
        End();

        await ReportEndedAsync(session, ct);

        var (failure, success) = await CarryOutAsync(session, ct);

        await ReleaseHoldsAsync(session, ct);

        if (failure is { } refused)
        {
            await SendAsync([new WiredTradeCancelledMessageComposer { FailureType = refused }], ct);

            return;
        }

        await SendAsync(
            [
                new WiredTransactionSuccessMessageComposer
                {
                    Contents = new()
                    {
                        Type = success,
                        RewardContents = null,
                        RewardText = null,
                        OpenByDefault = false,
                    },
                },
                new WiredTradeCompletedMessageComposer(),
            ],
            ct
        );
    }

    public Task CancelAsync(WiredTransactionFailureType reason, CancellationToken ct) =>
        _state.Session is { } session ? EndAsync(session, reason, ct) : Task.CompletedTask;

    /// <summary>The room carries the trade out; what to tell the player on success.</summary>
    private async Task<(
        WiredTransactionFailureType? Failure,
        WiredTransactionSuccessType Success
    )> CarryOutAsync(WiredTradeSession session, CancellationToken ct)
    {
        var room = _grainFactory.GetRoomGrain(session.RoomId);
        var ctx = ActionContext.CreateForPlayer(_state.PlayerId, session.RoomId);

        try
        {
            if (session.Contract is not { } request)
            {
                var deposit = await room.DepositIntoWiredChestAsync(
                    ctx,
                    session.TargetId,
                    [.. session.Offer.Select(x => x.ItemId)],
                    ct
                );

                return (deposit.Failure, WiredTransactionSuccessType.Deposit);
            }

            // A donation goes through once, whatever it is.
            var times = WiredContractOffers.TimesToCarryOut(
                request,
                request.IsDonation ? 1 : WiredContractOffers.TimesMet(request, session.Offer)
            );
            var failure = await room.CompleteWiredContractTradeAsync(
                ctx,
                request,
                [.. session.Offer],
                times,
                ct
            );

            return (
                failure,
                request.Contract.Type == WiredContractType.Trade
                    ? WiredTransactionSuccessType.Trade
                    : WiredTransactionSuccessType.Payment
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Wired trade of {Count} items by player {PlayerId} with {TargetId} in room {RoomId} failed",
                session.Offer.Count,
                _state.PlayerId,
                session.TargetId,
                session.RoomId
            );

            return (WiredTransactionFailureType.InternalError, WiredTransactionSuccessType.Deposit);
        }
    }

    private Task TimeOutAsync(CancellationToken ct) =>
        _state.Session is { Contract: not null } session
            ? EndAsync(session, WiredTransactionFailureType.Timeout, ct)
            : Task.CompletedTask;

    private Task FinishCancelAsync(CancellationToken ct) =>
        _state.Session is { IsCancelPending: true } session
            ? EndAsync(session, WiredTransactionFailureType.TradeCancelled, ct)
            : Task.CompletedTask;

    /// <summary>Ends a trade that did not go through: the window closes and the triggers hear why.</summary>
    private async Task EndAsync(
        WiredTradeSession session,
        WiredTransactionFailureType reason,
        CancellationToken ct
    )
    {
        End();

        await ReleaseHoldsAsync(session, ct);
        await ReportEndedAsync(session, ct);

        await SendAsync([new WiredTradeCancelledMessageComposer { FailureType = reason }], ct);

        if (session.Contract is { } request)
            await _grainFactory
                .GetRoomGrain(session.RoomId)
                .ReportWiredTransactionFailedAsync(_state.PlayerId, request.SourceId, reason, ct);
    }

    /// <summary>
    /// Makes way for a new trade. A contract trade wired cancelled is replaced quietly: the
    /// window stays, and the cancellation is still reported. True when a trade was replaced,
    /// which the client then does without closing its window.
    /// </summary>
    private async Task<bool> EndForReplacementAsync(CancellationToken ct)
    {
        if (_state.Session is not { } session)
            return false;

        End();

        await ReleaseHoldsAsync(session, ct);
        await ReportEndedAsync(session, ct);

        if (session is { IsCancelPending: true, Contract: { } request })
            await _grainFactory
                .GetRoomGrain(session.RoomId)
                .ReportWiredTransactionFailedAsync(
                    _state.PlayerId,
                    request.SourceId,
                    WiredTransactionFailureType.TradeCancelled,
                    ct
                );

        return true;
    }

    /// <summary>
    /// Has the chests set aside what the trade gives for as often as the window shows it. False
    /// when they have not enough: what was set aside before stays, and the trade cannot be
    /// accepted until the offer fits it again.
    /// </summary>
    private async Task<bool> HoldRewardAsync(WiredTradeSession session, CancellationToken ct)
    {
        if (session.Contract is not { Contract.Type: WiredContractType.Trade } request)
            return true;

        var times = WiredContractOffers.TimesShown(request, session.Offer);

        if (times == session.HeldTimes && !session.IsOutOfFunds)
            return true;

        if (await TryHoldAsync(session, request, times, ct))
        {
            session.HeldTimes = times;
            session.IsOutOfFunds = false;

            return true;
        }

        await TryHoldAsync(session, request, session.HeldTimes, ct);
        session.IsOutOfFunds = true;

        return false;
    }

    /// <summary>
    /// Asks the chests in turn, each for what the ones before it had not. A chest that cannot be
    /// asked counts as having nothing.
    /// </summary>
    private async Task<bool> TryHoldAsync(
        WiredTradeSession session,
        WiredContractTradeRequest request,
        int times,
        CancellationToken ct
    )
    {
        var missing = (times > 0 ? WiredContractOffers.Reward(request.Contract, times) : null)
            ?? new TradeRequirementRuleSnapshot { Nodes = [] };
        var items = ImmutableArray.CreateBuilder<FurnitureItemSnapshot>();
        var coins = 0;

        foreach (var chestId in request.ChestIds)
        {
            // A chest already holding for this trade is asked again even for nothing: the new
            // hold takes the old one's place.
            if (missing.Nodes.IsEmpty && !session.HeldInChests.Contains(chestId))
                continue;

            session.HeldInChests.Add(chestId);

            try
            {
                var held = await _grainFactory
                    .GetWiredChestGrain(chestId)
                    .HoldAsync(_state.PlayerId, missing, ct);

                items.AddRange(held.Items);
                coins += held.Coins;
                missing = held.Missing;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Wired chest {ChestId} in room {RoomId} could not set aside a trade's reward for player {PlayerId}",
                    chestId,
                    session.RoomId,
                    _state.PlayerId
                );
            }
        }

        session.HeldItems = items.ToImmutable();
        session.HeldCoins = coins;

        return missing.Nodes.IsEmpty;
    }

    /// <summary>
    /// The trade is over: the chests may give what they set aside again. A chest that cannot be
    /// told is logged; it forgets its holds when it unloads.
    /// </summary>
    private async Task ReleaseHoldsAsync(WiredTradeSession session, CancellationToken ct)
    {
        if (session.HeldInChests.Count == 0)
            return;

        try
        {
            await Task.WhenAll(
                session.HeldInChests.Select(chestId =>
                    _grainFactory.GetWiredChestGrain(chestId).ReleaseHoldAsync(_state.PlayerId, ct)
                )
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Could not release what wired chests set aside for player {PlayerId} in room {RoomId}",
                _state.PlayerId,
                session.RoomId
            );
        }

        session.HeldInChests.Clear();
    }

    /// <summary>
    /// Tells the room where the trade is now, for its <c>@transaction.*</c> variables. Habbo's
    /// hold a deposit into a chest too, without a contract and met no times (official client
    /// capture 2026-12-25, qlab-ctx62).
    /// </summary>
    private Task ReportProgressAsync(WiredTradeSession session, CancellationToken ct) =>
        _grainFactory
            .GetRoomGrain(session.RoomId)
            .ReportWiredTransactionProgressAsync(
                _state.PlayerId,
                new()
                {
                    StartedAtMs = session.StartedAtMs,
                    ContractId = session.Contract?.SourceId,
                    State = session.IsAccepted
                        ? WiredTransactionStateType.Confirmed
                        : WiredTransactionStateType.AddingItems,
                    CanAccept = CanAccept(session),
                    Multiplier = TimesMet(session),
                },
                ct
            );

    /// <summary>Tells the room the trade ended, so its variables let go of it.</summary>
    private Task ReportEndedAsync(WiredTradeSession session, CancellationToken ct) =>
        _grainFactory
            .GetRoomGrain(session.RoomId)
            .ReportWiredTransactionProgressAsync(_state.PlayerId, null, ct);

    private void End()
    {
        _state.Session = null;

        StopTimers();
    }

    /// <summary>
    /// Nothing calls this grain while the player looks at the trade window, and Orleans collects
    /// an idle activation while its player stays online, which would forget the trade and leave
    /// the window open on offers that go nowhere. An open trade keeps it loaded for
    /// <see cref="WiredChestConfig.TradeKeepAliveMinutes"/> past each action, and a contract at
    /// least until it times out.
    /// </summary>
    private void KeepWhileTrading()
    {
        var keep = TimeSpan.FromMinutes(_config.TradeKeepAliveMinutes);

        if (_state.Session?.Contract is { TimeoutSeconds: > 0 } request)
        {
            var timeout = TimeSpan.FromSeconds(request.TimeoutSeconds) + TIMEOUT_MARGIN;

            if (timeout > keep)
                keep = timeout;
        }

        DelayDeactivation(keep);
    }

    private void StopTimers()
    {
        _timeoutTimer?.Dispose();
        _timeoutTimer = null;
        _cancelTimer?.Dispose();
        _cancelTimer = null;
    }

    /// <summary>
    /// What may be offered. A deposit takes credit furni into a credit chest and other tradeable
    /// furni into a furni chest; a contract takes what its requirements ask for.
    /// </summary>
    private static bool Fits(WiredTradeSession session, FurnitureItemSnapshot item) =>
        session.Contract is { } request
            ? WiredContractOffers.CanOffer(request, item)
            : item.Definition.CanTrade
                && item.RoomId <= 0
                && CreditFurniValue.TryParse(item.Definition.Name, out _)
                    == (session.Kind == WiredChestKind.Coins);

    /// <summary>
    /// Whether a deposit offering this item too would hold more than the chest takes: Habbo's
    /// <c>wired_transactions.notification.trade_error.9</c> ("Exceeds the chest's capacity").
    /// A credit chest counts the credits its credit furni are worth.
    /// </summary>
    private bool ExceedsChestCapacity(WiredTradeSession session, FurnitureItemSnapshot item)
    {
        if (session.Contract is not null)
            return false;

        var offered = session.Offer.Append(item).Sum(x => CapacityTaken(session.Kind, x));

        return offered > session.FreeCapacity;
    }

    private static long CapacityTaken(WiredChestKind kind, FurnitureItemSnapshot item) =>
        kind != WiredChestKind.Coins ? 1
        : CreditFurniValue.TryParse(item.Definition.Name, out var credits) ? credits
        : 0;

    private static bool CanAccept(WiredTradeSession session) =>
        session.Contract is { } request
            ? !session.IsOutOfFunds && WiredContractOffers.CanAccept(request, session.Offer)
            : session.Offer.Count > 0;

    /// <summary>How often the offer meets the contract; a deposit has none to meet.</summary>
    private static int TimesMet(WiredTradeSession session) =>
        session.Contract is { } request ? WiredContractOffers.TimesMet(request, session.Offer) : 0;

    private static TradeRequirementSnapshot BuildRequirement(WiredContractTradeRequest request) =>
        new()
        {
            Type = request.IsDonation ? request.DonationType : TradeRequirementType.Rules,
            YouGetText = request.Contract.ReceiveText,
            // A trade contract has no layout of its own, and Habbo sends none.
            LayoutType =
                request.Contract.Type == WiredContractType.Trade ? string.Empty
                : request.Contract.LayoutType.Length > 0 ? request.Contract.LayoutType
                : GENERIC_LAYOUT,
            Rules = request.IsDonation
                ? null
                : new()
                {
                    Definition = request.Contract.Definition,
                    Type = request.RulesType,
                    // Each is one in the other's mode.
                    Multiplier =
                        request.RulesType == TradeRequirementRulesType.AutoMultiplier
                            ? 1
                            : request.Multiplier,
                    AutoMultiplierMax =
                        request.RulesType == TradeRequirementRulesType.AutoMultiplier
                            ? request.Multiplier
                            : 1,
                },
        };

    /// <summary>
    /// The window's two sides: the player's offer with the credits their credit furni are worth,
    /// and what the chests set aside for them. The client reads <c>Extra</c> as how many times
    /// the requirements are met; a deposit and a donation have none.
    /// </summary>
    private WiredTradeItemsUpdateMessageComposer BuildItemsUpdate(WiredTradeSession session) =>
        new()
        {
            FirstPlayerId = _state.PlayerId,
            FirstItems = [.. session.Offer],
            FirstCredits = session.Contract is null
                ? 0
                : WiredContractOffers.Credits(session.Offer),
            SecondPlayerId = PlayerId.Parse(0),
            SecondItems = session.HeldItems,
            SecondCredits = session.HeldCoins,
            CanAccept = CanAccept(session),
            Extra = TimesMet(session),
        };

    private Task SendAsync(IReadOnlyList<IComposer> composers, CancellationToken ct) =>
        _grainFactory.GetPlayerPresenceGrain(_state.PlayerId).SendComposerAsync(composers, ct);
}
