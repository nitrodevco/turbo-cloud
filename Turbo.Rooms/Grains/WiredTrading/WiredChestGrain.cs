using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Context;
using Turbo.Database.Entities.WiredTrading;
using Turbo.Database.Extensions;
using Turbo.Database.Movements;
using Turbo.Furniture.Custody;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Inventory.Factories;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Vault;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Movements.Enums;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Vault;
using Turbo.Primitives.Vault.Enums;
using Turbo.Primitives.WiredTrading;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Grains;
using Turbo.Primitives.WiredTrading.Snapshots;
using Turbo.Rooms.Configuration;

namespace Turbo.Rooms.Grains.WiredTrading;

/// <summary>
/// One wired chest's contents. Write-through: every move commits the rows, the credits and its
/// log entry in one database transaction before memory changes or anyone is told, so there is
/// nothing to flush on deactivation.
/// <para>
/// The furni a chest holds are ordinary <c>furniture</c> rows pointing at it (keeping their id,
/// serial and extra data), owned by the chest's owner. A deposit takes rows a player holds in no
/// room and no chest and tells their inventory to let go; a withdrawal re-owns rows to the
/// receiver and tells their inventory to take them. The credits are the chest's own row.
/// </para>
/// <para>
/// Awaits inventories and wallets, never a room: the room awaits this grain.
/// </para>
/// </summary>
internal sealed class WiredChestGrain : Grain, IWiredChestGrain
{
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory;
    private readonly WiredChestConfig _config;
    private readonly IGrainFactory _grainFactory;
    private readonly IFurnitureDefinitionProvider _defsProvider;
    private readonly IInventoryFurnitureLoader _furnitureLoader;
    private readonly IFurnitureCustody _custody;
    private readonly IAssetMovementRecorder _movements;
    private readonly IIncomeRewardService _incomeRewards;
    private readonly ILogger<IWiredChestGrain> _logger;

    private static readonly IReadOnlyDictionary<ChestItemTypeSnapshot, int> NoItems =
        new Dictionary<ChestItemTypeSnapshot, int>();

    private readonly WiredChestLiveState _state;

    public WiredChestGrain(
        IDbContextFactory<TurboDbContext> dbCtxFactory,
        IOptions<WiredChestConfig> config,
        IGrainFactory grainFactory,
        IFurnitureDefinitionProvider defsProvider,
        IInventoryFurnitureLoader furnitureLoader,
        IFurnitureCustody custody,
        IAssetMovementRecorder movements,
        IIncomeRewardService incomeRewards,
        ILogger<IWiredChestGrain> logger
    )
    {
        _dbCtxFactory = dbCtxFactory;
        _config = config.Value;
        _grainFactory = grainFactory;
        _defsProvider = defsProvider;
        _furnitureLoader = furnitureLoader;
        _custody = custody;
        _movements = movements;
        _incomeRewards = incomeRewards;
        _logger = logger;

        _state = new() { ChestId = RoomObjectId.Parse((int)this.GetPrimaryKeyLong()) };
    }

    public override async Task OnActivateAsync(CancellationToken ct)
    {
        try
        {
            await HydrateAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load wired chest {ChestId}", _state.ChestId);

            throw;
        }
    }

    public Task<WiredChestSummarySnapshot> GetSummaryAsync(
        WiredChestSettingsSnapshot chest,
        CancellationToken ct
    ) => Task.FromResult(BuildSummary(chest));

    public async Task<int> OpenAsync(
        WiredChestSettingsSnapshot chest,
        PlayerId viewerId,
        CancellationToken ct
    )
    {
        if (
            !_state.ViewerIds.Contains(viewerId)
            && _state.ViewerIds.Count >= _config.MaxViewersPerChest
        )
        {
            _logger.LogWarning(
                "Wired chest {ChestId} already has {Count} viewers; player {PlayerId} was not let in",
                _state.ChestId,
                _state.ViewerIds.Count,
                viewerId
            );

            return _state.ViewerIds.Count;
        }

        _state.ViewerIds.Add(viewerId);

        if (chest.Kind == WiredChestKind.Coins)
        {
            await _grainFactory.SendComposerToPlayerAsync(
                viewerId,
                new CoinsChestContentsMessageComposer
                {
                    ChestId = _state.ChestId,
                    Coins = _state.Coins,
                    IsUpdate = false,
                },
                ct
            );
        }
        else
        {
            var fragments = ComposerFragments.Build(
                [.. _state.Items.Select(x => x.ToStorageSnapshot())],
                _config.ContentsFragmentSize,
                (total, index, items) =>
                    new ItemsChestContentsChunkMessageComposer
                    {
                        ChestId = _state.ChestId,
                        TotalFragments = total,
                        FragmentNo = index,
                        Items = items,
                    }
            );

            await _grainFactory.GetPlayerPresenceGrain(viewerId).SendComposerAsync(fragments, ct);
        }

        return _state.ViewerIds.Count;
    }

    public Task<int> CloseAsync(PlayerId viewerId, CancellationToken ct)
    {
        _state.ViewerIds.Remove(viewerId);

        return Task.FromResult(_state.ViewerIds.Count);
    }

    public Task<WiredChestHoldSnapshot> HoldAsync(
        PlayerId playerId,
        TradeRequirementRuleSnapshot wanted,
        CancellationToken ct
    )
    {
        _state.Holds.Remove(playerId);

        var taken = HeldItemIds(tradeOf: null);
        var freeCoins = _state.Coins - HeldCoins(tradeOf: null);
        var items = new List<WiredChestStoredItem>();
        var missing = ImmutableArray.CreateBuilder<TradeRequirementNodeSnapshot>();
        var coins = 0;

        foreach (var node in wanted.Nodes)
        {
            int found;

            if (node.Type == TradeRequirementNodeType.Coin)
            {
                found = Math.Clamp(node.Amount, 0, Math.Max(0, freeCoins - coins));
                coins += found;
            }
            else
            {
                var picked = _state
                    .Items.Where(x => x.Type == node.ItemType && !taken.Contains(x.Item.ItemId))
                    .Take(node.Amount)
                    .ToList();

                items.AddRange(picked);
                taken.UnionWith(picked.Select(x => x.Item.ItemId));
                found = picked.Count;
            }

            if (found < node.Amount)
                missing.Add(node with { Amount = node.Amount - found });
        }

        if (items.Count > 0 || coins > 0)
        {
            _state.Holds[playerId] = new()
            {
                ItemIds = [.. items.Select(x => x.Item.ItemId)],
                Coins = coins,
            };

            // The holds are memory only; an idle chest would forget them with the trade open.
            DelayDeactivation(TimeSpan.FromMinutes(_config.TradeKeepAliveMinutes));
        }

        return Task.FromResult(
            new WiredChestHoldSnapshot
            {
                Items = [.. items.Select(x => x.Item.GetSnapshot())],
                Coins = coins,
                Missing = new() { Nodes = missing.ToImmutable() },
            }
        );
    }

    public Task ReleaseHoldAsync(PlayerId playerId, CancellationToken ct)
    {
        _state.Holds.Remove(playerId);

        return Task.CompletedTask;
    }

    public Task<WiredChestSummarySnapshot> GetFreeContentsAsync(
        WiredChestSettingsSnapshot chest,
        PlayerId? tradeOf,
        CancellationToken ct
    )
    {
        var held = HeldItemIds(tradeOf);
        var free = _state.Items.Where(x => !held.Contains(x.Item.ItemId)).ToList();

        return Task.FromResult(
            BuildSummary(chest) with
            {
                ItemCount = free.Count,
                Coins = Math.Max(0, _state.Coins - HeldCoins(tradeOf)),
                CountsByType = CountByType(free.Select(x => x.Type)).ToImmutableDictionary(),
            }
        );
    }

    public Task<WiredChestMoveResultSnapshot> DepositAsync(
        WiredChestDepositRequest request,
        CancellationToken ct
    ) =>
        request.Chest.Kind == WiredChestKind.Coins
            ? DepositCoinsAsync(request, ct)
            : DepositFurniAsync(request, ct);

    public Task<WiredChestMoveResultSnapshot> WithdrawAsync(
        WiredChestWithdrawRequest request,
        CancellationToken ct
    ) =>
        request.Chest.Kind == WiredChestKind.Coins
            ? WithdrawCoinsAsync(request, ct)
            : WithdrawFurniAsync(request, ct);

    public async Task<(
        UpgradeChestResultType Result,
        WiredChestSummarySnapshot Summary
    )> UpgradeAsync(
        WiredChestSettingsSnapshot chest,
        PlayerId payerId,
        int upgrades,
        CancellationToken ct
    )
    {
        if (chest.IsStarter)
            return (UpgradeChestResultType.StarterChest, BuildSummary(chest));

        if (payerId != chest.OwnerId)
            return (UpgradeChestResultType.NotOwner, BuildSummary(chest));

        var maxUpgrades =
            chest.Kind == WiredChestKind.Coins
                ? _config.CoinsMaxUpgrades
                : _config.FurniMaxUpgrades;

        if (upgrades <= 0 || _state.CapacityLevel + upgrades > maxUpgrades)
            return (UpgradeChestResultType.AtMaximumCapacity, BuildSummary(chest));

        var credits = CurrencyKind.Credits;
        var diamonds = CurrencyKind.ActivityPoints(_config.DiamondsActivityPointType);
        List<WalletDebitRequest> debits =
        [
            .. new[]
            {
                (Kind: credits, Amount: _config.UpgradeCostCredits * upgrades),
                (Kind: diamonds, Amount: _config.UpgradeCostDiamonds * upgrades),
            }
                .Where(x => x.Amount > 0)
                .Select(x => new WalletDebitRequest { CurrencyKind = x.Kind, Amount = x.Amount }),
        ];

        var cause = MovementCause.New(
            MovementCauses.WIRED_CHEST_UPGRADE,
            payerId.Value,
            _state.ChestId.Value
        );

        var purchase = await _grainFactory.BuyAsync(
            payerId,
            debits,
            cause,
            goodsCause => RaiseCapacityAsync(upgrades, goodsCause, ct),
            _logger,
            ct
        );

        if (!purchase.IsBought)
            return (
                purchase.Debit.Failure?.CurrencyKind switch
                {
                    null => UpgradeChestResultType.Error4,
                    var kind when kind == credits => UpgradeChestResultType.InsufficientCredits,
                    _ => UpgradeChestResultType.InsufficientDiamonds,
                },
                BuildSummary(chest)
            );

        // Saved, but the answer was lost on the way: the row is read again.
        if (purchase.Goods is null)
            await HydrateAsync(CancellationToken.None);

        return (UpgradeChestResultType.Success, BuildSummary(chest));
    }

    /// <summary>
    /// Writes the upgrades and closes the charge that paid for them. Null, logged, when they could
    /// not be written.
    /// </summary>
    private async Task<WiredChestEntity?> RaiseCapacityAsync(
        int upgrades,
        MovementCause cause,
        CancellationToken ct
    )
    {
        try
        {
            await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

            var row = await GetOrAddChestRowAsync(dbCtx, ct);

            row.CapacityLevel += upgrades;
            dbCtx.HandOverPaid(cause);

            await dbCtx.SaveChangesAsync(ct);

            _state.CapacityLevel = row.CapacityLevel;

            return row;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to raise the capacity of wired chest {ChestId} by {Upgrades}",
                _state.ChestId,
                upgrades
            );

            return null;
        }
    }

    private async Task HydrateAsync(CancellationToken ct)
    {
        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var chestId = _state.ChestId.Value;
        var row = await dbCtx
            .WiredChests.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ItemEntityId == chestId, ct);

        _state.Coins = row?.Coins ?? 0;
        _state.CapacityLevel = row?.CapacityLevel ?? 0;

        var rows = await dbCtx
            .Furnitures.AsNoTracking()
            .Where(x => x.ChestItemEntityId == chestId)
            .OrderBy(x => x.ChestTransactionId)
            .ThenByDescending(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.PlayerEntityId,
                x.FurnitureDefinitionEntityId,
                x.ExtraData,
                x.CreatedAt,
                x.ChestTransactionId,
            })
            .ToListAsync(ct);

        foreach (var stored in rows)
        {
            var definition = _defsProvider.TryGetDefinition(stored.FurnitureDefinitionEntityId);

            // A row whose definition is gone cannot be shown or handed out; leave it, loudly.
            if (definition is null)
            {
                _logger.LogWarning(
                    "Furniture {ItemId} in wired chest {ChestId} uses missing definition {DefinitionId}; left out",
                    stored.Id,
                    _state.ChestId,
                    stored.FurnitureDefinitionEntityId
                );

                continue;
            }

            var item = _furnitureLoader.Create(
                stored.Id,
                stored.PlayerEntityId,
                string.Empty,
                definition,
                stored.ExtraData,
                stored.CreatedAt
            );

            _state.Items.Add(
                new(
                    item,
                    ChestItemTypes.Of(definition, item.GetSnapshot().StuffData),
                    stored.ChestTransactionId ?? 0
                )
            );
        }

        foreach (var stored in _state.Items)
            InsertAtRandom(stored.Item.ItemId);
    }

    private static bool IsContractPayment(WiredChestDepositRequest request) =>
        request.Type is WiredTransactionType.ContractPayment or WiredTransactionType.ContractTrade;

    private async Task<WiredChestMoveResultSnapshot> DepositFurniAsync(
        WiredChestDepositRequest request,
        CancellationToken ct
    )
    {
        var offered = await ReadOfferAsync(request, ct);

        if (offered.Failure is { } refused)
            return WiredChestMoveResultSnapshot.Failed(refused, BuildSummary(request.Chest));

        var items = offered.Items;

        if (items.Any(x => CreditFurniValue.TryParse(x.Definition.Name, out _)))
            return WiredChestMoveResultSnapshot.Failed(
                WiredTransactionFailureType.Invalid,
                BuildSummary(request.Chest)
            );

        // A contract payment goes in past the capacity: Habbo completed a payment into a furni
        // chest at capacity 0, and the chest then passed the item to its owner (official client
        // capture 2026-10-25, wired matrix action.47.B6, 2/2; FurnitureWiredChestLogic
        // .OverflowToOwnerAsync).
        if (
            !IsContractPayment(request)
            && _state.Items.Count + items.Length > Capacity(request.Chest, request.Capacity)
        )
            return WiredChestMoveResultSnapshot.Failed(
                WiredTransactionFailureType.ExceedsCapacity,
                BuildSummary(request.Chest)
            );

        var counts = CountByType(items.Select(x => ChestItemTypes.Of(x.Definition, x.StuffData)));
        var ids = items.Select(x => x.ItemId.Value).ToList();
        var depositorId = request.DepositorId.Value;
        var chestId = _state.ChestId.Value;
        long transactionId;

        await using (var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct))
        await using (var tx = await dbCtx.Database.BeginTransactionAsync(ct))
        {
            var log = NewTransaction(request, counts, coins: 0, isDeposit: true);

            dbCtx.WiredChestTransactions.Add(log);

            await dbCtx.SaveChangesAsync(ct);

            transactionId = log.Id;

            var moved = await _custody.PutInHolderAsync(
                dbCtx,
                request.DepositorId,
                items,
                new FurniHolder(chestId, request.Chest.OwnerId, transactionId),
                ChestCause(MovementCauses.WIRED_CHEST_DEPOSIT, transactionId),
                ct
            );

            if (!moved)
            {
                await tx.RollbackAsync(ct);

                _logger.LogWarning(
                    "Deposit of {Count} items by player {PlayerId} into wired chest {ChestId} did not find all of them; rolled back",
                    ids.Count,
                    request.DepositorId,
                    _state.ChestId
                );

                return WiredChestMoveResultSnapshot.Failed(
                    WiredTransactionFailureType.FundsGone,
                    BuildSummary(request.Chest)
                );
            }

            await TrimLogsAsync(dbCtx, ct);
            await tx.CommitAsync(ct);
        }

        var added = new List<WiredChestStoredItem>(items.Length);

        // Of what went in together the newest furni counts as first in, whatever order it was
        // offered in (official client capture 2026-12-25: pairs offered both ways round and four
        // at once, first in first out and last in first out).
        foreach (var item in items.OrderByDescending(x => x.ItemId.Value))
        {
            var stored = new WiredChestStoredItem(
                _furnitureLoader.CreateFromFurnitureItemSnapshot(
                    item,
                    request.Chest.OwnerId,
                    string.Empty
                ),
                ChestItemTypes.Of(item.Definition, item.StuffData),
                transactionId
            );

            _state.Items.Add(stored);
            added.Add(stored);
            InsertAtRandom(item.ItemId);
        }

        await TellAfterCommitAsync(
            async () =>
            {
                await _grainFactory
                    .GetInventoryGrain(request.DepositorId)
                    .ReleaseFurnitureAsync(
                        [.. items.Select(x => x.ItemId)],
                        CancellationToken.None
                    );

                await SendToViewersAsync(
                    new ItemsChestContentsUpdatedMessageComposer
                    {
                        ChestId = _state.ChestId,
                        RemovedItemIds = [],
                        AddedItems = [.. added.Select(x => x.ToStorageSnapshot())],
                    },
                    CancellationToken.None
                );
            },
            transactionId
        );

        return Moved(request.Chest, transactionId, coins: 0, counts);
    }

    private async Task<WiredChestMoveResultSnapshot> DepositCoinsAsync(
        WiredChestDepositRequest request,
        CancellationToken ct
    )
    {
        var offered = await ReadOfferAsync(request, ct);

        if (offered.Failure is { } refused)
            return WiredChestMoveResultSnapshot.Failed(refused, BuildSummary(request.Chest));

        var items = offered.Items;
        var coins = 0;

        foreach (var item in items)
        {
            if (!CreditFurniValue.TryParse(item.Definition.Name, out var value))
                return WiredChestMoveResultSnapshot.Failed(
                    WiredTransactionFailureType.Invalid,
                    BuildSummary(request.Chest)
                );

            coins = checked(coins + value);
        }

        // As for furni: a contract payment goes in past the capacity (official client capture
        // 2026-12-25, qlab-ctx69 and ctx70).
        if (
            !IsContractPayment(request)
            && (long)_state.Coins + coins > Capacity(request.Chest, request.Capacity)
        )
            return WiredChestMoveResultSnapshot.Failed(
                WiredTransactionFailureType.ExceedsCapacity,
                BuildSummary(request.Chest)
            );

        var ids = items.Select(x => x.ItemId.Value).ToList();
        var depositorId = request.DepositorId.Value;
        long transactionId;

        await using (var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct))
        await using (var tx = await dbCtx.Database.BeginTransactionAsync(ct))
        {
            var log = NewTransaction(request, NoItems, coins, isDeposit: true);

            dbCtx.WiredChestTransactions.Add(log);

            // The movements name the transaction, which exists once its row is inserted.
            await dbCtx.SaveChangesAsync(ct);

            transactionId = log.Id;

            var cause = ChestCause(MovementCauses.WIRED_CHEST_DEPOSIT, transactionId);

            // The credit furni are spent: they become the chest's credits and nothing else.
            if (
                !await _custody.DestroyInInventoryAsync(
                    dbCtx,
                    request.DepositorId,
                    items,
                    cause,
                    ct
                )
            )
            {
                await tx.RollbackAsync(ct);

                _logger.LogWarning(
                    "Credit deposit of {Count} items by player {PlayerId} into wired chest {ChestId} did not find all of them; rolled back",
                    ids.Count,
                    request.DepositorId,
                    _state.ChestId
                );

                return WiredChestMoveResultSnapshot.Failed(
                    WiredTransactionFailureType.FundsGone,
                    BuildSummary(request.Chest)
                );
            }

            var row = await GetOrAddChestRowAsync(dbCtx, ct);

            row.Coins += coins;

            RecordChestCredits(
                dbCtx,
                cause.StartingAt(cause.FirstSeq + items.Length),
                coins,
                credited: true
            );

            await dbCtx.SaveChangesAsync(ct);
            await TrimLogsAsync(dbCtx, ct);
            await tx.CommitAsync(ct);

            _state.Coins = row.Coins;
        }

        await TellAfterCommitAsync(
            async () =>
            {
                await _grainFactory
                    .GetInventoryGrain(request.DepositorId)
                    .ReleaseFurnitureAsync(
                        [.. items.Select(x => x.ItemId)],
                        CancellationToken.None
                    );

                await SendCoinsToViewersAsync(CancellationToken.None);
            },
            transactionId
        );

        return Moved(request.Chest, transactionId, coins, NoItems);
    }

    /// <summary>
    /// How much a withdrawal takes of what there is. A player who asks for more than the chest
    /// holds gets all of it: five ducks asked of two held gave the two, and fifty credits of one
    /// the one, without an error (official client capture 2026-12-25, qlab-ctx64 and ctx69). None
    /// asked for is answered as an empty chest is, whatever it holds (qlab-ctx68). Wired giving
    /// gets what it asks for or nothing.
    /// </summary>
    private static int AmountToTake(WiredChestWithdrawRequest request, int available) =>
        request.Amount is not { } amount ? available
        : request.Type == WiredTransactionType.Manual ? Math.Min(amount, available)
        : amount;

    private async Task<WiredChestMoveResultSnapshot> WithdrawCoinsAsync(
        WiredChestWithdrawRequest request,
        CancellationToken ct
    )
    {
        // The owner may take what is set aside for a trade; nothing else may.
        var free = MayTakeHeld(request)
            ? _state.Coins
            : _state.Coins - HeldCoins(request.FromHold ? request.ReceiverId : null);
        var amount = AmountToTake(request, free);

        if (free <= 0 || amount <= 0)
            return WiredChestMoveResultSnapshot.Failed(
                WiredTransactionFailureType.Empty,
                BuildSummary(request.Chest)
            );

        if (amount > free)
            return WiredChestMoveResultSnapshot.Failed(
                WiredTransactionFailureType.InsufficientFunds,
                BuildSummary(request.Chest)
            );

        long transactionId;
        MovementCause cause;

        await using (var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct))
        await using (var tx = await dbCtx.Database.BeginTransactionAsync(ct))
        {
            var row = await GetOrAddChestRowAsync(dbCtx, ct);

            if (row.Coins < amount)
            {
                await tx.RollbackAsync(ct);

                _logger.LogError(
                    "Wired chest {ChestId} holds {Stored} credits but its grain counted {Counted}; withdrawal refused",
                    _state.ChestId,
                    row.Coins,
                    _state.Coins
                );

                _state.Coins = row.Coins;

                return WiredChestMoveResultSnapshot.Failed(
                    WiredTransactionFailureType.FundsGone,
                    BuildSummary(request.Chest)
                );
            }

            row.Coins -= amount;

            var log = NewTransaction(request, NoItems, amount, isDeposit: false);

            dbCtx.WiredChestTransactions.Add(log);

            // The movement names the transaction, which exists once its row is inserted.
            await dbCtx.SaveChangesAsync(ct);

            transactionId = log.Id;
            cause = ChestCause(MovementCauses.WIRED_CHEST_WITHDRAW, transactionId);

            RecordChestCredits(dbCtx, cause, amount, credited: false);

            await dbCtx.SaveChangesAsync(ct);
            await TrimLogsAsync(dbCtx, ct);
            await tx.CommitAsync(ct);

            _state.Coins = row.Coins;
        }

        if (request.FromHold && _state.Holds.TryGetValue(request.ReceiverId, out var own))
            own.Coins = Math.Max(0, own.Coins - amount);

        CancelTradesWithoutFunds();

        // Referenced by the transaction, so a retried credit can never pay twice. One operation
        // with the chest's side: out of the chest (seq 0), into the wallet. Credits wired gives
        // wait in the receiver's earnings window instead, under the box's category: the official
        // server leaves the purse as it is and its client says "You can claim your credits in the
        // earnings window" (official client capture 2026-10-24, wired matrix action.45.R3;
        // RewardNotificationView.as:41, WIN63-202610201032); the claim pays the purse. That window,
        // or a full chest's own notice, is all the receiver is told: no IncomeRewardNotification
        // came with an overflow, and no IncomeRewardStatus with five gives (2026-12-25, qlab-ctx69
        // and ctx70).
        var credited = await PayOutAsync(request, amount, transactionId, cause);

        if (!credited)
        {
            _logger.LogError(
                "Player {PlayerId} could not be paid {Amount} credits from wired chest {ChestId} (transaction {TransactionId}); putting them back",
                request.ReceiverId,
                amount,
                _state.ChestId,
                transactionId
            );

            await RestoreCoinsAsync(transactionId, amount, cause, CancellationToken.None);

            return WiredChestMoveResultSnapshot.Failed(
                WiredTransactionFailureType.InternalError,
                BuildSummary(request.Chest)
            );
        }

        await TellAfterCommitAsync(
            () => SendCoinsToViewersAsync(CancellationToken.None),
            transactionId
        );

        return Moved(request.Chest, transactionId, amount, NoItems);
    }

    private async Task<WiredChestMoveResultSnapshot> WithdrawFurniAsync(
        WiredChestWithdrawRequest request,
        CancellationToken ct
    )
    {
        var held = HeldItemIds(request.FromHold ? request.ReceiverId : null);
        var ordered = Ordered(request.Order)
            .Where(x => request.ItemType is null || x.Type == request.ItemType);

        // The owner may take what is set aside for a trade, after everything else (that it comes
        // last is inferred); a trade going through takes its own first; nothing else touches it.
        var candidates = (
            MayTakeHeld(request)
                ? ordered.OrderBy(x => held.Contains(x.Item.ItemId))
                : ordered
                    .Where(x => !held.Contains(x.Item.ItemId))
                    .OrderByDescending(x => request.FromHold && IsHeldFor(request.ReceiverId, x))
        ).ToList();

        var amount = AmountToTake(request, candidates.Count);

        if (candidates.Count == 0 || amount <= 0)
            return WiredChestMoveResultSnapshot.Failed(
                WiredTransactionFailureType.Empty,
                BuildSummary(request.Chest)
            );

        if (amount > candidates.Count)
            return WiredChestMoveResultSnapshot.Failed(
                WiredTransactionFailureType.InsufficientFunds,
                BuildSummary(request.Chest)
            );

        var taken = candidates.Take(amount).ToList();
        var counts = CountByType(taken.Select(x => x.Type));
        var ids = taken.Select(x => x.Item.ItemId.Value).ToList();
        var chestId = _state.ChestId.Value;
        long transactionId;

        await using (var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct))
        await using (var tx = await dbCtx.Database.BeginTransactionAsync(ct))
        {
            var log = NewTransaction(request, counts, coins: 0, isDeposit: false);

            dbCtx.WiredChestTransactions.Add(log);

            await dbCtx.SaveChangesAsync(ct);

            transactionId = log.Id;

            var moved = await _custody.TakeOutOfHolderAsync(
                dbCtx,
                new FurniHolder(chestId, request.Chest.OwnerId),
                [.. taken.Select(x => x.Item.GetSnapshot())],
                request.ReceiverId,
                ChestCause(MovementCauses.WIRED_CHEST_WITHDRAW, transactionId),
                ct
            );

            if (!moved)
            {
                await tx.RollbackAsync(ct);

                _logger.LogError(
                    "Withdrawal of {Count} items from wired chest {ChestId} did not find all of them; rolled back and reloading",
                    ids.Count,
                    _state.ChestId
                );

                await ReloadAsync(ct);

                return WiredChestMoveResultSnapshot.Failed(
                    WiredTransactionFailureType.FundsGone,
                    BuildSummary(request.Chest)
                );
            }

            await TrimLogsAsync(dbCtx, ct);
            await tx.CommitAsync(ct);
        }

        var takenIds = taken.Select(x => x.Item.ItemId).ToHashSet();

        _state.Items.RemoveAll(x => takenIds.Contains(x.Item.ItemId));
        _state.RandomOrder.RemoveAll(takenIds.Contains);

        if (request.FromHold && _state.Holds.TryGetValue(request.ReceiverId, out var own))
            own.ItemIds.ExceptWith(takenIds);

        CancelTradesWithoutFunds();

        await TellAfterCommitAsync(
            async () =>
            {
                await _grainFactory
                    .GetInventoryGrain(request.ReceiverId)
                    .ReceiveFurnitureAsync(
                        [
                            .. taken.Select(x =>
                                _furnitureLoader
                                    .CreateFromFurnitureItemSnapshot(
                                        x.Item.GetSnapshot(),
                                        request.ReceiverId,
                                        request.ReceiverName
                                    )
                                    .GetSnapshot()
                            ),
                        ],
                        CancellationToken.None
                    );

                await SendToViewersAsync(
                    new ItemsChestContentsUpdatedMessageComposer
                    {
                        ChestId = _state.ChestId,
                        RemovedItemIds = [.. ids],
                        AddedItems = [],
                    },
                    CancellationToken.None
                );
            },
            transactionId
        );

        return Moved(request.Chest, transactionId, coins: 0, counts);
    }

    /// <summary>
    /// Only what wired hands out leaves alone what a trade has set aside. The owner withdrawing,
    /// an overflow and a payment given back take anything.
    /// </summary>
    private static bool MayTakeHeld(WiredChestWithdrawRequest request) =>
        !request.FromHold
        && request.Type is not (WiredTransactionType.Wired or WiredTransactionType.ContractReward);

    /// <summary>The furni set aside, other than for the trade of <paramref name="tradeOf"/>.</summary>
    private HashSet<RoomObjectId> HeldItemIds(PlayerId? tradeOf) =>
        [.. _state.Holds.Where(x => x.Key != tradeOf).SelectMany(x => x.Value.ItemIds)];

    private int HeldCoins(PlayerId? tradeOf) =>
        _state.Holds.Where(x => x.Key != tradeOf).Sum(x => x.Value.Coins);

    private bool IsHeldFor(PlayerId playerId, WiredChestStoredItem stored) =>
        _state.Holds.TryGetValue(playerId, out var hold)
        && hold.ItemIds.Contains(stored.Item.ItemId);

    /// <summary>
    /// Ends every open trade whose furni or credits have left the chest: Habbo cancelled one with
    /// 7 the moment the chest's owner withdrew them (official client capture 2026-12-25, 2/2).
    /// Told, not awaited: the trade grain awaits this one.
    /// </summary>
    private void CancelTradesWithoutFunds()
    {
        if (_state.Holds.Count == 0)
            return;

        var stored = _state.Items.Select(x => x.Item.ItemId).ToHashSet();
        var coins = _state.Coins;

        foreach (var (playerId, hold) in _state.Holds.ToList())
        {
            if (coins >= hold.Coins && hold.ItemIds.IsSubsetOf(stored))
            {
                coins -= hold.Coins;

                continue;
            }

            _state.Holds.Remove(playerId);
            _grainFactory
                .GetWiredTradeGrain(playerId)
                .CancelAsync(WiredTransactionFailureType.FundsGone, CancellationToken.None)
                .LogAndForget(
                    _logger,
                    "cancel the trade of player {PlayerId} whose funds left wired chest {ChestId}",
                    playerId,
                    _state.ChestId
                );
        }
    }

    /// <summary>
    /// The items a deposit offers, as the depositor's inventory holds them now. Each must be
    /// there, tradeable, and named once.
    /// </summary>
    private async Task<(
        ImmutableArray<FurnitureItemSnapshot> Items,
        WiredTransactionFailureType? Failure
    )> ReadOfferAsync(WiredChestDepositRequest request, CancellationToken ct)
    {
        var ids = request.ItemIds.IsDefault ? [] : request.ItemIds.Distinct().ToImmutableArray();

        if (ids.IsEmpty)
            return ([], WiredTransactionFailureType.Empty);

        if (ids.Length > _config.MaxItemsPerDeposit)
            return ([], WiredTransactionFailureType.TooManyOffers);

        var items = await _grainFactory
            .GetInventoryGrain(request.DepositorId)
            .GetItemSnapshotsAsync(ids, ct);

        if (items.Length != ids.Length || items.Any(x => !x.Definition.CanTrade))
            return ([], WiredTransactionFailureType.Invalid);

        return (items, null);
    }

    /// <summary>
    /// Pays the receiver the credits a committed withdrawal took out of the chest: into their
    /// earnings under the request's category, or their purse. False when they were not paid. A
    /// call that throws is tried once more, which the reference keeps from paying twice; one
    /// that throws again counts as not paid, so the caller puts the credits back rather than
    /// leave them in neither place. Never cancelled: the chest's side is already committed.
    /// </summary>
    private async Task<bool> PayOutAsync(
        WiredChestWithdrawRequest request,
        int amount,
        long transactionId,
        MovementCause cause
    )
    {
        try
        {
            return await CreditReceiverAsync(request, amount, transactionId, cause);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Paying player {PlayerId} {Amount} credits from wired chest {ChestId} (transaction {TransactionId}) failed; trying once more under the same reference",
                request.ReceiverId,
                amount,
                _state.ChestId,
                transactionId
            );
        }

        try
        {
            return await CreditReceiverAsync(request, amount, transactionId, cause);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Paying player {PlayerId} {Amount} credits from wired chest {ChestId} (transaction {TransactionId}) failed twice; treated as refused",
                request.ReceiverId,
                amount,
                _state.ChestId,
                transactionId
            );

            return false;
        }
    }

    private async Task<bool> CreditReceiverAsync(
        WiredChestWithdrawRequest request,
        int amount,
        long transactionId,
        MovementCause cause
    ) =>
        request.EarningsCategory is { } category
            ? await _incomeRewards.DepositQuietlyAsync(
                request.ReceiverId,
                category,
                VaultRewardType.Credits,
                amount,
                CreditReference(transactionId),
                CancellationToken.None
            )
            : await _grainFactory
                .GetPlayerWalletGrain(request.ReceiverId)
                .CreditAsync(
                    CurrencyKind.Credits,
                    amount,
                    CreditReference(transactionId),
                    cause.StartingAt(cause.FirstSeq + 1),
                    CancellationToken.None
                ) != WalletCreditResult.Rejected;

    /// <summary>
    /// Tells the inventory and the players looking inside about a move that is already
    /// committed. A failure here is logged and goes no further: the rows are right, and an
    /// exception would reach the room as a move that did not happen, leaving its count of the
    /// chest wrong.
    /// </summary>
    private async Task TellAfterCommitAsync(Func<Task> tell, long transactionId)
    {
        try
        {
            await tell();
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Wired chest {ChestId} committed transaction {TransactionId} but could not tell the inventory or its viewers",
                _state.ChestId,
                transactionId
            );
        }
    }

    /// <summary>
    /// Puts back credits the wallet refused, as the refund of the withdrawal's
    /// <paramref name="cause"/>: back into the chest from nowhere.
    /// </summary>
    private async Task RestoreCoinsAsync(
        long transactionId,
        int amount,
        MovementCause cause,
        CancellationToken ct
    )
    {
        try
        {
            await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);
            await using var tx = await dbCtx.Database.BeginTransactionAsync(ct);

            var row = await GetOrAddChestRowAsync(dbCtx, ct);

            row.Coins += amount;

            RecordChestCredits(dbCtx, cause.ForRefund(), amount, credited: true);

            var log = await dbCtx.WiredChestTransactions.FirstOrDefaultAsync(
                x => x.Id == transactionId,
                ct
            );

            if (log is not null)
                dbCtx.WiredChestTransactions.Remove(log);

            await dbCtx.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            _state.Coins = row.Coins;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to put {Amount} credits back into wired chest {ChestId} after transaction {TransactionId}",
                amount,
                _state.ChestId,
                transactionId
            );
        }
    }

    private async Task ReloadAsync(CancellationToken ct)
    {
        _state.Items.Clear();
        _state.RandomOrder.Clear();

        await HydrateAsync(ct);

        CancelTradesWithoutFunds();
    }

    /// <summary>
    /// Keeps the chest's newest <see cref="WiredChestConfig.MaxLogsPerChest"/> transactions. An
    /// older one goes, or only its entries for this chest when it also moved another chest's.
    /// </summary>
    private async Task TrimLogsAsync(TurboDbContext dbCtx, CancellationToken ct)
    {
        if (_config.MaxLogsPerChest <= 0)
            return;

        var chestId = _state.ChestId.Value;
        var newestDropped = await dbCtx
            .WiredChestTransactions.Where(x => x.Entries.Any(entry => entry.ChestItemId == chestId))
            .OrderByDescending(x => x.Id)
            .Skip(_config.MaxLogsPerChest)
            .Select(x => (long?)x.Id)
            .FirstOrDefaultAsync(ct);

        if (newestDropped is not { } cutoff)
            return;

        // Entries go with their transaction (cascade).
        await dbCtx
            .WiredChestTransactions.Where(x =>
                x.Id <= cutoff
                && x.Entries.Any(entry => entry.ChestItemId == chestId)
                && x.Entries.All(entry => entry.ChestItemId == chestId)
            )
            .ExecuteDeleteAsync(ct);

        await dbCtx
            .WiredChestTransactionEntries.Where(x =>
                x.ChestItemId == chestId && x.TransactionEntityId <= cutoff
            )
            .ExecuteDeleteAsync(ct);
    }

    private async Task<WiredChestEntity> GetOrAddChestRowAsync(
        TurboDbContext dbCtx,
        CancellationToken ct
    )
    {
        var chestId = _state.ChestId.Value;
        var row = await dbCtx.WiredChests.FirstOrDefaultAsync(x => x.ItemEntityId == chestId, ct);

        if (row is not null)
            return row;

        row = new WiredChestEntity { ItemEntityId = chestId };

        dbCtx.WiredChests.Add(row);

        return row;
    }

    private WiredChestTransactionEntity NewTransaction(
        WiredChestDepositRequest request,
        IReadOnlyDictionary<ChestItemTypeSnapshot, int> counts,
        int coins,
        bool isDeposit
    ) =>
        NewTransaction(
            request.Chest,
            request.DepositorId,
            request.DepositorName,
            request.Type,
            request.DefinitionInfo,
            counts,
            coins,
            isDeposit
        );

    private WiredChestTransactionEntity NewTransaction(
        WiredChestWithdrawRequest request,
        IReadOnlyDictionary<ChestItemTypeSnapshot, int> counts,
        int coins,
        bool isDeposit
    ) =>
        NewTransaction(
            request.Chest,
            request.ReceiverId,
            request.ReceiverName,
            request.Type,
            request.DefinitionInfo,
            counts,
            coins,
            isDeposit
        );

    private WiredChestTransactionEntity NewTransaction(
        WiredChestSettingsSnapshot chest,
        PlayerId playerId,
        string playerName,
        WiredTransactionType type,
        string definitionInfo,
        IReadOnlyDictionary<ChestItemTypeSnapshot, int> counts,
        int coins,
        bool isDeposit
    )
    {
        var log = new WiredChestTransactionEntity
        {
            RoomId = chest.RoomId.Value,
            Type = type,
            PlayerId = playerId.Value,
            PlayerName = Truncate(playerName, 64),
            DefinitionInfo = Truncate(definitionInfo, 255),
            CreatedAt = DateTime.UtcNow,
        };

        if (coins > 0)
            log.Entries.Add(
                new WiredChestTransactionEntryEntity
                {
                    ChestItemId = _state.ChestId.Value,
                    IsDeposit = isDeposit,
                    IsCoins = true,
                    PosterId = string.Empty,
                    Count = coins,
                }
            );

        foreach (var (type2, count) in counts)
            log.Entries.Add(
                new WiredChestTransactionEntryEntity
                {
                    ChestItemId = _state.ChestId.Value,
                    IsDeposit = isDeposit,
                    IsWallItem = type2.IsWallItem,
                    TypeId = type2.TypeId,
                    PosterId = Truncate(type2.LegacyPosterId, 64),
                    Count = count,
                }
            );

        return log;
    }

    private WiredChestMoveResultSnapshot Moved(
        WiredChestSettingsSnapshot chest,
        long transactionId,
        int coins,
        IReadOnlyDictionary<ChestItemTypeSnapshot, int> counts
    ) =>
        new()
        {
            Failure = null,
            TransactionId = transactionId,
            Coins = coins,
            Items =
            [
                .. counts.Select(x => new WiredTransactionItemCountSnapshot
                {
                    Type = x.Key,
                    Count = x.Value,
                }),
            ],
            Summary = BuildSummary(chest),
        };

    private WiredChestSummarySnapshot BuildSummary(WiredChestSettingsSnapshot chest) =>
        new()
        {
            ItemCount = _state.Items.Count,
            Coins = _state.Coins,
            CapacityLevel = _state.CapacityLevel,
            MaxCapacity = MaxCapacity(chest),
            CountsByType = CountByType(_state.Items.Select(x => x.Type)).ToImmutableDictionary(),
            Preview = BuildPreview(chest),
        };

    /// <summary>The most the chest holds: what its level allows, lowered by what its owner set.</summary>
    private int Capacity(WiredChestSettingsSnapshot chest, int ownerCapacity) =>
        Math.Min(MaxCapacity(chest), Math.Max(0, ownerCapacity));

    private int MaxCapacity(WiredChestSettingsSnapshot chest)
    {
        var coins = chest.Kind == WiredChestKind.Coins;

        if (chest.IsStarter)
            return coins ? _config.CoinsStarterCapacity : _config.FurniStarterCapacity;

        return coins
            ? _config.CoinsInitialCapacity + _config.CoinsUpgradeCapacity * _state.CapacityLevel
            : _config.FurniInitialCapacity + _config.FurniUpgradeCapacity * _state.CapacityLevel;
    }

    private ImmutableArray<ChestItemTypeSnapshot> BuildPreview(WiredChestSettingsSnapshot chest)
    {
        var amount = Math.Clamp(chest.PreviewAmount, 0, _config.MaxPreviewItems);

        if (chest.Kind != WiredChestKind.Furni || amount == 0 || _state.Items.Count == 0)
            return [];

        IEnumerable<WiredChestStoredItem> source = chest.PreviewMode switch
        {
            WiredChestPreviewMode.Random or WiredChestPreviewMode.RandomDistinct =>
                _state.Items.OrderBy(_ => Random.Shared.Next()),
            WiredChestPreviewMode.MostRecent or WiredChestPreviewMode.MostRecentDistinct =>
                Enumerable.Reverse(_state.Items),
            WiredChestPreviewMode.Oldest or WiredChestPreviewMode.OldestDistinct => _state.Items,
            WiredChestPreviewMode.NextRandom => Ordered(WiredChestIterationMode.Random),
            _ => [],
        };

        var types = source.Select(x => x.Type);

        if (
            chest.PreviewMode
            is WiredChestPreviewMode.RandomDistinct
                or WiredChestPreviewMode.MostRecentDistinct
                or WiredChestPreviewMode.OldestDistinct
        )
            types = types.Distinct();

        return [.. types.Take(amount)];
    }

    private IEnumerable<WiredChestStoredItem> Ordered(WiredChestIterationMode order)
    {
        switch (order)
        {
            case WiredChestIterationMode.LastInFirstOut:
                return Enumerable.Reverse(_state.Items);
            case WiredChestIterationMode.Random:
            {
                var byId = _state.Items.ToDictionary(x => x.Item.ItemId);

                return _state.RandomOrder.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
            }
            default:
                return _state.Items;
        }
    }

    private void InsertAtRandom(RoomObjectId itemId) =>
        _state.RandomOrder.Insert(Random.Shared.Next(_state.RandomOrder.Count + 1), itemId);

    private static Dictionary<ChestItemTypeSnapshot, int> CountByType(
        IEnumerable<ChestItemTypeSnapshot> types
    )
    {
        var counts = new Dictionary<ChestItemTypeSnapshot, int>();

        foreach (var type in types)
            counts[type] = counts.GetValueOrDefault(type) + 1;

        return counts;
    }

    private Task SendCoinsToViewersAsync(CancellationToken ct) =>
        SendToViewersAsync(
            new CoinsChestContentsMessageComposer
            {
                ChestId = _state.ChestId,
                Coins = _state.Coins,
                IsUpdate = true,
            },
            ct
        );

    private Task SendToViewersAsync(IComposer composer, CancellationToken ct) =>
        _state.ViewerIds.Count == 0
            ? Task.CompletedTask
            : _grainFactory.SendComposerToPlayersAsync(_state.ViewerIds, composer, ct);

    private static string CreditReference(long transactionId) => $"wiredchest:{transactionId}";

    /// <summary>
    /// Why a chest move happens: wired moves it, not a player, so the actor is the server, and
    /// the chest transaction is what caused it.
    /// </summary>
    private static MovementCause ChestCause(string cause, long transactionId) =>
        MovementCause.New(cause, 0, transactionId);

    /// <summary>
    /// The chest's credits going up (<paramref name="credited"/>) or down by
    /// <paramref name="amount"/>: a currency that nobody owns while the chest holds it.
    /// </summary>
    private void RecordChestCredits(
        TurboDbContext dbCtx,
        MovementCause cause,
        int amount,
        bool credited
    )
    {
        var chest = new AssetPlace(0, PlaceKind.ChestCredits, _state.ChestId.Value, null);

        _movements.Record(
            dbCtx,
            AssetMovement.For(
                cause,
                cause.FirstSeq,
                DateTime.UtcNow,
                new AssetRef(AssetKind.Currency, 0, 0, CurrencyKind.Credits),
                credited ? AssetPlace.Nowhere : chest,
                credited ? chest : AssetPlace.Nowhere,
                amount
            )
        );
    }

    private static string Truncate(string value, int length) =>
        value.Length <= length ? value : value[..length];
}
