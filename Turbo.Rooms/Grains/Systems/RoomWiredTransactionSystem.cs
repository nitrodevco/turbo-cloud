using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Trading;
using Turbo.Primitives.WiredTrading;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Snapshots;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredTrading;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// Carries out the transactions wired offers players: a contract's reward paid out of chests,
/// and a confirmed payment or trade, paid into chests and rewarded out of them. Whatever the
/// outcome, it raises the event the transaction triggers listen to.
/// <para>
/// A transaction checks that the chests can cover everything before it moves anything. The room
/// is not reentrant, so nothing else moves chest contents in between. A step can still fail
/// after the payment went in (an offered furni left the inventory since, a write failed): the
/// payment is then given back, so a failed transaction never keeps it.
/// </para>
/// </summary>
public sealed class RoomWiredTransactionSystem(RoomGrain roomGrain) : RoomGrainComponent(roomGrain)
{
    /// <summary>
    /// The failures the room's chests or boxes are to blame for, by the name Habbo's room log
    /// gives each. It counts a TRANSACTION_FAILURE for these and for no other recorded one: not a
    /// cancelled trade (0, 3), an offer that does not do (1), a timed out one (2), one open
    /// already (4) or a user who may not trade (8) (official client captures 2026-10-24 and
    /// 2026-12-25).
    /// </summary>
    private static readonly FrozenDictionary<WiredTransactionFailureType, string> LOGGED_FAILURES =
        new Dictionary<WiredTransactionFailureType, string>
        {
            [WiredTransactionFailureType.Misconfig] = "MISCONFIG_TOO_MANY_OR_NO_CONTRACTS",
            [WiredTransactionFailureType.InsufficientFunds] = "NO_SUFFICIENT_FUNDS",
            [WiredTransactionFailureType.FundsGone] = "FUNDS_NO_LONGER_AVAILABLE",
            [WiredTransactionFailureType.Empty] = "EMPTY_TRANSACTION",
            [WiredTransactionFailureType.NoOrLockedChests] = "NO_WIRED_CHESTS_OR_LOCKED",
        }.ToFrozenDictionary();

    private readonly Dictionary<PlayerId, WiredTransactionProgressSnapshot> _progress = [];

    /// <summary>
    /// Keeps where a player's open trade with wired is, a contract's or a deposit into a chest,
    /// as their trade grain reports it; null forgets it once it ended. One that opened while they
    /// were leaving is cancelled as <see cref="PlayerLeft"/> does.
    /// </summary>
    public void SetProgress(PlayerId playerId, WiredTransactionProgressSnapshot? progress)
    {
        if (progress is null)
            _progress.Remove(playerId);
        else
            _progress[playerId] = progress;

        if (progress is not null && !AvatarModule.TryGetPlayer(playerId, out _))
            PlayerLeft(playerId);
    }

    /// <summary>
    /// A player who leaves with a trade with wired open has it cancelled as if they pressed
    /// Cancel: WiredTradeCancelled 0, the offered item kept, and for a contract's Transaction
    /// Failed fired (official client capture 2026-10-25T04-56-47 / 04-57-34, wired matrix
    /// action.47.B2 / trigger.26.B2, 2/2; a deposit into a chest 2026-12-25, qlab-ctx62, 3/3,
    /// about 30 ms after leaving). Told, not awaited: the trade grain calls this room back.
    /// </summary>
    public void PlayerLeft(PlayerId playerId)
    {
        if (_progress.ContainsKey(playerId))
            GrainFactory
                .GetWiredTradeGrain(playerId)
                .CancelAsync(WiredTransactionFailureType.UserCancelled, CancellationToken.None)
                .LogAndForget(Logger, "cancel the wired trade of a player leaving the room");
    }

    /// <summary>The player's open trade with wired, if they have one here.</summary>
    public bool TryGetProgress(
        PlayerId playerId,
        [NotNullWhen(true)] out WiredTransactionProgressSnapshot? progress
    ) => _progress.TryGetValue(playerId, out progress);

    /// <summary>Pays a contract's reward to a player and tells them, or says why it could not.</summary>
    public async Task<WiredTransactionFailureType?> RewardAsync(
        IRoomPlayer player,
        IReadOnlyList<FurnitureWiredChestLogic> chests,
        WiredContractSnapshot contract,
        RoomObjectId sourceId,
        int times,
        CancellationToken ct
    )
    {
        var reward = WiredContractOffers.Reward(contract, times);
        // Short of the reward is 6, as for the give boxes; 7 is a trade whose funds were there
        // when it opened (official client capture 2026-12-25: five asked of one held).
        var failure =
            reward is null ? WiredTransactionFailureType.Misconfig
            : !await CanCoverAsync(chests, reward, tradeOf: null, ct)
                ? WiredTransactionFailureType.InsufficientFunds
            : await GiveAsync(
                player,
                chests,
                reward,
                WiredTransactionType.ContractReward,
                DefinitionInfo(sourceId, times),
                EarningsCategoryOf(contract),
                fromHold: false,
                ct
            );

        if (failure is { } refused)
        {
            await FailAsync(player.PlayerId, sourceId, refused, notify: true, ct);

            return refused;
        }

        // Told, not awaited: this runs in the room tick.
        GrainFactory
            .SendComposerToPlayerAsync(
                player.PlayerId,
                new WiredTransactionSuccessMessageComposer
                {
                    Contents = new()
                    {
                        Type = WiredTransactionSuccessType.Rewarded,
                        RewardContents = reward,
                        RewardText = contract.RewardText,
                        OpenByDefault = contract.ShowDialog,
                    },
                },
                CancellationToken.None
            )
            .LogAndForget(
                Logger,
                "tell player {PlayerId} of a contract's reward in room {RoomId}",
                player.PlayerId,
                _roomGrain.RoomId
            );

        await CompleteAsync(player.PlayerId, sourceId, Figures(times, [], reward), ct);

        return null;
    }

    /// <summary>
    /// A payment or trade the player confirmed: their payment goes into the chests, then what the
    /// contract gives comes out of them. Null when it went through.
    /// </summary>
    public async Task<WiredTransactionFailureType?> CompleteTradeAsync(
        ActionContext ctx,
        WiredContractTradeRequest request,
        ImmutableArray<FurnitureItemSnapshot> payment,
        int times,
        CancellationToken ct
    )
    {
        var paidInto = new List<FurnitureWiredChestLogic>();
        var failure = await CarryOutTradeAsync(ctx, request, payment, times, paidInto, ct);

        if (failure is { } refused)
        {
            await FailAsync(ctx.PlayerId, request.SourceId, refused, notify: false, ct);

            return failure;
        }

        await CompleteAsync(
            ctx.PlayerId,
            request.SourceId,
            Figures(
                times,
                payment,
                request.Contract.Type == WiredContractType.Trade
                    ? WiredContractOffers.Reward(request.Contract, times)
                    : null
            ),
            ct
        );

        var type =
            request.Contract.Type == WiredContractType.Trade
                ? WiredTransactionType.ContractTrade
                : WiredTransactionType.ContractPayment;
        var info = DefinitionInfo(request.SourceId, times);

        foreach (var chest in paidInto)
            await chest.OverflowToOwnerAsync(type, info, ct);

        return null;
    }

    /// <summary>
    /// A transaction ended without going through; the triggers hear why, and the player when
    /// <paramref name="notify"/> says so.
    /// </summary>
    public Task FailAsync(
        PlayerId playerId,
        RoomObjectId sourceId,
        WiredTransactionFailureType reason,
        bool notify,
        CancellationToken ct
    )
    {
        if (notify)
            TellFailure(playerId, reason);
        else
            Report(playerId, reason);

        return _roomGrain.PublishRoomEventAsync(
            new WiredTransactionFailedEvent
            {
                RoomId = _roomGrain.RoomId,
                CausedBy = ActionContext.CreateForWired(_roomGrain.RoomId),
                PlayerId = playerId,
                SourceId = sourceId,
                Reason = reason,
            },
            ct
        );
    }

    /// <summary>
    /// Whether wired may move chest contents to or from the player. Habbo refuses a player who
    /// may not trade before it looks at what the chests hold: an empty chest, an insufficient one
    /// and a reward all answered 8 to an account without the trading pass (official client
    /// capture 2026-10-24). Who may trade is the hotel's trade policy (trading pass, permission).
    /// </summary>
    public async Task<bool> MayTradeAsync(
        PlayerId playerId,
        bool givingAway,
        CancellationToken ct
    ) => await _roomGrain._tradePolicy.MayTradeAsync(playerId, givingAway, ct);

    /// <summary>
    /// Tells the player why wired, or a chest they took from, could not give to or take from
    /// them; the room counts and logs what is its own fault. Told, not awaited: the boxes call
    /// it in the room tick.
    /// </summary>
    public void TellFailure(PlayerId playerId, WiredTransactionFailureType reason)
    {
        Report(playerId, reason);

        GrainFactory
            .SendComposerToPlayerAsync(
                playerId,
                new WiredTransactionFailMessageComposer { FailureType = reason },
                CancellationToken.None
            )
            .LogAndForget(
                Logger,
                "tell player {PlayerId} that a wired transaction failed in room {RoomId}",
                playerId,
                _roomGrain.RoomId
            );
    }

    /// <summary>
    /// A chest box that could not start: nothing to give from or to, or a contract that cannot
    /// make a transaction. Habbo tells no player and fires no Transaction Failed; the room counts
    /// a TRANSACTION_FAILURE and sends its <c>wired.error</c> bubble, at most once per cooldown
    /// (official client capture 2026-10-24: bubbles 30 s to 79 s after the previous, none 2.4 s
    /// to 15.6 s after, 11 fires). What its log names each of these is not recorded.
    /// </summary>
    public void ReportMisconfigured() =>
        WiredMonitorSystem.RecordError(WiredErrorKind.TransactionFailure, NowMs());

    /// <summary>
    /// Initiate Transaction with no contract, or more than one: as
    /// <see cref="ReportMisconfigured"/>, and the log names it, without a user.
    /// </summary>
    public void ReportNoContract() => Report(null, WiredTransactionFailureType.Misconfig);

    /// <summary>
    /// Counts a failure of <see cref="LOGGED_FAILURES"/> and writes it in the room's log, every
    /// time where the count and its bubble come once per cooldown (official client capture
    /// 2026-12-25, the 144 lines of a room's log: "Transaction failure: EMPTY_TRANSACTION.
    /// (userId=..., userName=...)" as DEBUG, after the "Wired error" line of the ones counted).
    /// </summary>
    private void Report(PlayerId? playerId, WiredTransactionFailureType reason)
    {
        if (!LOGGED_FAILURES.TryGetValue(reason, out var name))
            return;

        ReportMisconfigured();

        var userName =
            playerId is { } id && AvatarModule.TryGetPlayer(id, out var player)
                ? player.Name
                : "null";

        WiredMonitorSystem.RecordSystemLog(
            WiredLogLevelType.Debug,
            $"Transaction failure: {name}. (userId={playerId?.Value ?? -1}, userName={userName})"
        );
    }

    /// <summary>The chests among these ids that stand here and wired may use.</summary>
    public List<FurnitureWiredChestLogic> UsableChests(IEnumerable<RoomObjectId> chestIds) =>
        [
            .. chestIds
                .Select(id => FurniModule.TryGetFloorItem(id, out var item) ? item.Logic : null)
                .OfType<FurnitureWiredChestLogic>()
                .Where(x => x.IsUsableByWired),
        ];

    public static string DefinitionInfo(RoomObjectId sourceId, int times) =>
        $"contract:{sourceId.Value} x{times}";

    private async Task<WiredTransactionFailureType?> CarryOutTradeAsync(
        ActionContext ctx,
        WiredContractTradeRequest request,
        ImmutableArray<FurnitureItemSnapshot> payment,
        int times,
        ICollection<FurnitureWiredChestLogic> paidInto,
        CancellationToken ct
    )
    {
        if (!AvatarModule.TryGetPlayer(ctx.PlayerId, out var player))
            return WiredTransactionFailureType.Invalid;

        var chests = UsableChests(request.ChestIds);

        if (chests.Count == 0)
            return WiredTransactionFailureType.NoOrLockedChests;

        var reward =
            request.Contract.Type == WiredContractType.Trade
                ? WiredContractOffers.Reward(request.Contract, times)
                : null;

        if (reward is not null && !await CanCoverAsync(chests, reward, player.PlayerId, ct))
            return WiredTransactionFailureType.FundsGone;

        var credits = payment
            .Where(x => CreditFurniValue.TryParse(x.Definition.Name, out _))
            .ToImmutableArray();
        var furni = payment.Except(credits).ToImmutableArray();
        var creditValue = WiredContractOffers.Credits(credits);
        var coinChest = credits.IsEmpty
            ? null
            : ChestToPayInto(chests, WiredChestKind.Coins, creditValue);
        var furniChest = furni.IsEmpty
            ? null
            : ChestToPayInto(chests, WiredChestKind.Furni, furni.Length);

        // Locked or taken away since the trade opened, which it does with a chest of each kind.
        if ((!credits.IsEmpty && coinChest is null) || (!furni.IsEmpty && furniChest is null))
            return WiredTransactionFailureType.NoOrLockedChests;

        var type =
            request.Contract.Type == WiredContractType.Trade
                ? WiredTransactionType.ContractTrade
                : WiredTransactionType.ContractPayment;
        var info = DefinitionInfo(request.SourceId, times);

        var taken = new List<(FurnitureWiredChestLogic Chest, int Amount)>();
        WiredTransactionFailureType? failed = null;

        foreach (
            var (chest, items, amount) in new[]
            {
                (furniChest, furni, furni.Length),
                (coinChest, credits, creditValue),
            }
        )
        {
            if (chest is null || items.IsEmpty)
                continue;

            var paid = await chest.TakePaymentAsync(
                player.PlayerId,
                player.Name,
                [.. items.Select(x => x.ItemId)],
                type,
                info,
                ct
            );

            if (paid.Failure is { } failure)
            {
                failed = failure;

                break;
            }

            paidInto.Add(chest);
            taken.Add((chest, amount));
        }

        // A trade contract has no earnings category: the credits it gives go to the purse at once
        // (official client capture 2026-12-25, qlab-ctx69: a duck for a credit).
        if (failed is null && reward is not null)
            failed = await GiveAsync(player, chests, reward, type, info, null, fromHold: true, ct);

        if (failed is not null)
            await ReturnPaymentAsync(player, taken, type, info);

        return failed;
    }

    /// <summary>
    /// Gives back what a transaction that then failed had already paid into the chests, newest
    /// payment first. Never cancelled: the payment is committed, and the player is owed it
    /// whatever became of the request. A part that cannot be returned is logged with what it
    /// was, for an operator to put right.
    /// </summary>
    private async Task ReturnPaymentAsync(
        IRoomPlayer player,
        List<(FurnitureWiredChestLogic Chest, int Amount)> taken,
        WiredTransactionType type,
        string info
    )
    {
        foreach (var (chest, amount) in Enumerable.Reverse(taken))
        {
            var returned = await chest.ReturnPaymentAsync(
                player.PlayerId,
                player.Name,
                amount,
                type,
                $"{info} returned",
                CancellationToken.None
            );

            if (returned.Failure is { } failure)
                Logger.LogError(
                    "Player {PlayerId} is owed {Amount} {Kind} their failed transaction ({Info}) paid into wired chest {ChestId} in room {RoomId}; returning it failed with {Failure}",
                    player.PlayerId,
                    amount,
                    chest.Kind,
                    info,
                    chest.Context.ObjectId,
                    _roomGrain.RoomId,
                    failure
                );
        }
    }

    /// <summary>
    /// Pays every element of a reward out of the chests that hold it; the caller checked that
    /// they do. A trade takes what it had set aside (<paramref name="fromHold"/>).
    /// </summary>
    private async Task<WiredTransactionFailureType?> GiveAsync(
        IRoomPlayer player,
        IReadOnlyList<FurnitureWiredChestLogic> chests,
        TradeRequirementRuleSnapshot reward,
        WiredTransactionType type,
        string info,
        WiredEarningsCategory? earningsCategory,
        bool fromHold,
        CancellationToken ct
    )
    {
        PlayerId? tradeOf = fromHold ? player.PlayerId : null;

        foreach (var node in reward.Nodes)
        {
            var remaining = node.Amount;
            var kind =
                node.Type == TradeRequirementNodeType.Coin
                    ? WiredChestKind.Coins
                    : WiredChestKind.Furni;

            foreach (var chest in chests.Where(x => x.Kind == kind))
            {
                if (remaining <= 0)
                    break;

                var free = await FreeContentsAsync(chest, tradeOf, ct);
                var take = Math.Min(remaining, Holds(chest.Kind, free, node));

                if (take <= 0)
                    continue;

                var given = await chest.GiveAsync(
                    player.PlayerId,
                    player.Name,
                    take,
                    node.ItemType,
                    WiredChestIterationMode.FirstInFirstOut,
                    type,
                    info,
                    earningsCategory,
                    fromHold,
                    ct
                );

                remaining -=
                    kind == WiredChestKind.Coins ? given.Coins : given.Items.Sum(x => x.Count);
            }

            if (remaining > 0)
            {
                Logger.LogError(
                    "Reward to player {PlayerId} in room {RoomId} came {Remaining} short of {Amount} after the chests said they held it",
                    player.PlayerId,
                    _roomGrain.RoomId,
                    remaining,
                    node.Amount
                );

                return WiredTransactionFailureType.InternalError;
            }
        }

        return null;
    }

    /// <summary>
    /// The earnings category a reward contract's credits wait under: the one its editor offers
    /// once the reward holds credits (RewardContract.as:45-47, WIN63-202610201032), as Give
    /// Currency files them (action.45.R3; a contract's Agency credit: official client capture
    /// 2026-12-25, qlab-ctx69).
    /// </summary>
    private static WiredEarningsCategory EarningsCategoryOf(WiredContractSnapshot contract) =>
        Enum.IsDefined((WiredEarningsCategory)contract.RewardCategory)
            ? (WiredEarningsCategory)contract.RewardCategory
            : WiredEarningsCategory.Games;

    /// <summary>
    /// What a chest may give now: what it holds, less what the open trades of others have set
    /// aside in it. While a user had an offer open on two of three furni, a give took the third
    /// and the next one failed (official client capture 2026-12-25). Without an open trade that
    /// is all it holds, and the chest is not asked.
    /// </summary>
    public ValueTask<WiredChestSummarySnapshot> FreeContentsAsync(
        FurnitureWiredChestLogic chest,
        PlayerId? tradeOf,
        CancellationToken ct
    ) =>
        _progress.Count == 0
            ? new(chest.Summary)
            : new(
                GrainFactory
                    .GetWiredChestGrain(chest.Context.ObjectId)
                    .GetFreeContentsAsync(chest.Settings, tradeOf, ct)
            );

    private async Task<bool> CanCoverAsync(
        IReadOnlyList<FurnitureWiredChestLogic> chests,
        TradeRequirementRuleSnapshot reward,
        PlayerId? tradeOf,
        CancellationToken ct
    )
    {
        var contents = await Task.WhenAll(
            chests.Select(async chest =>
                (chest.Kind, Free: await FreeContentsAsync(chest, tradeOf, ct))
            )
        );

        return reward
            .Nodes.GroupBy(node => (node.Type, node.ItemType))
            .All(group =>
                contents.Sum(chest => (long)Holds(chest.Kind, chest.Free, group.First()))
                >= group.Sum(node => (long)node.Amount)
            );
    }

    /// <summary>How much of what a node asks for a chest with these contents holds.</summary>
    private static int Holds(
        WiredChestKind kind,
        WiredChestSummarySnapshot contents,
        TradeRequirementNodeSnapshot node
    ) =>
        node.Type == TradeRequirementNodeType.Coin
            ? kind == WiredChestKind.Coins
                ? contents.Coins
                : 0
            : kind == WiredChestKind.Furni
            && node.ItemType is { } itemType
            && contents.CountsByType.TryGetValue(itemType, out var count)
                ? count
                : 0;

    /// <summary>
    /// The chest a payment of this kind goes into: the first with room for it, or else the first.
    /// A full one still takes it and passes the overflow to its owner
    /// (<see cref="FurnitureWiredChestLogic.OverflowToOwnerAsync"/>, after the transaction
    /// completed).
    /// </summary>
    private static FurnitureWiredChestLogic? ChestToPayInto(
        IReadOnlyCollection<FurnitureWiredChestLogic> chests,
        WiredChestKind kind,
        int amount
    ) =>
        chests.FirstOrDefault(x => x.Kind == kind && x.FreeCapacity >= amount)
        ?? chests.FirstOrDefault(x => x.Kind == kind);

    /// <summary>
    /// What a transaction moved, as the <c>@event.transaction_complete.*</c> variables read it: the
    /// payment into the chests and the reward out of them, furni and credits apart.
    /// </summary>
    private static TransactionFigures Figures(
        int times,
        ImmutableArray<FurnitureItemSnapshot> payment,
        TradeRequirementRuleSnapshot? reward
    )
    {
        var credits = payment
            .Where(x => CreditFurniValue.TryParse(x.Definition.Name, out _))
            .ToImmutableArray();
        var nodes = reward?.Nodes ?? [];

        return new(
            times,
            payment.Length - credits.Length,
            WiredContractOffers.Credits(credits),
            nodes.Where(x => x.Type != TradeRequirementNodeType.Coin).Sum(x => x.Amount),
            nodes.Where(x => x.Type == TradeRequirementNodeType.Coin).Sum(x => x.Amount)
        );
    }

    private readonly record struct TransactionFigures(
        int Multiplier,
        int DepositFurni,
        int DepositCoins,
        int WithdrawalFurni,
        int WithdrawalCoins
    );

    private Task CompleteAsync(
        PlayerId playerId,
        RoomObjectId sourceId,
        TransactionFigures figures,
        CancellationToken ct
    ) =>
        _roomGrain.PublishRoomEventAsync(
            new WiredTransactionCompletedEvent
            {
                RoomId = _roomGrain.RoomId,
                CausedBy = ActionContext.CreateForWired(_roomGrain.RoomId),
                PlayerId = playerId,
                SourceId = sourceId,
                Multiplier = figures.Multiplier,
                DepositFurniCount = figures.DepositFurni,
                DepositCoinsCount = figures.DepositCoins,
                WithdrawalFurniCount = figures.WithdrawalFurni,
                WithdrawalCoinsCount = figures.WithdrawalCoins,
            },
            ct
        );
}
