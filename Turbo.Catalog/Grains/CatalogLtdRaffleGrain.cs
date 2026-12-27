using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Catalog.Configuration;
using Turbo.Database.Context;
using Turbo.Database.Entities.Catalog;
using Turbo.Database.Extensions;
using Turbo.Events;
using Turbo.Furniture.Custody;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Events;
using Turbo.Primitives.Catalog.Grains;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Messages.Outgoing.Catalog;
using Turbo.Primitives.Messages.Outgoing.Collectibles;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Navigator;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Policies;

namespace Turbo.Catalog.Grains;

/// <summary>
/// The sale of one limited series, keyed by the series id, so concurrent buyers are serialized.
/// The series row is loaded on activation; entrants of the running batch live in memory only
/// and results are written through when the raffle runs. Deactivation runs a pending raffle
/// rather than lose its entrants.
/// </summary>
internal sealed class CatalogLtdRaffleGrain : Grain, ICatalogLtdRaffleGrain
{
    /// <summary>How long past the batch window the grain is kept from deactivating, so its draw can run.</summary>
    private static readonly TimeSpan DEACTIVATION_MARGIN = TimeSpan.FromMinutes(1);

    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory;
    private readonly CatalogConfig _config;
    private readonly IGrainFactory _grainFactory;
    private readonly ICatalogService _catalogService;
    private readonly INavigatorProvider _navigatorProvider;
    private readonly IFurnitureCustody _custody;
    private readonly IGamePolicies _policies;
    private readonly EventSystem _events;
    private readonly ILogger<ICatalogLtdRaffleGrain> _logger;

    private readonly CatalogLtdRaffleLiveState _state;

    private IDisposable? _raffleTimer;

    public CatalogLtdRaffleGrain(
        IDbContextFactory<TurboDbContext> dbCtxFactory,
        IOptions<CatalogConfig> config,
        IGrainFactory grainFactory,
        ICatalogService catalogService,
        INavigatorProvider navigatorProvider,
        IFurnitureCustody custody,
        IGamePolicies policies,
        EventSystem events,
        ILogger<ICatalogLtdRaffleGrain> logger
    )
    {
        _dbCtxFactory = dbCtxFactory;
        _config = config.Value;
        _grainFactory = grainFactory;
        _catalogService = catalogService;
        _navigatorProvider = navigatorProvider;
        _custody = custody;
        _policies = policies;
        _events = events;
        _logger = logger;

        // The grain is keyed by the limited series it raffles.
        _state = new() { SeriesId = this.GetLtdSeriesId() };
    }

    public override async Task OnActivateAsync(CancellationToken ct)
    {
        try
        {
            await ReloadSeriesAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to hydrate ltd raffle series {SeriesId}", _state.SeriesId);

            throw;
        }

        if (_state.Series != null)
            _state.RaffleFinished = _state.Series.IsRaffleFinished;
    }

    public override async Task OnDeactivateAsync(DeactivationReason reason, CancellationToken ct)
    {
        _raffleTimer?.Dispose();
        _raffleTimer = null;

        if (_state.CurrentBatchEntries.Count > 0)
        {
            try
            {
                await ExecuteRaffleAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to execute raffle during deactivation for series {SeriesId}",
                    _state.SeriesId
                );
            }
        }
    }

    public async Task<LtdRaffleEntryResult> EnterRaffleAsync(
        PlayerId playerId,
        CancellationToken ct
    )
    {
        if (_state.Series is not { IsAvailable: true })
        {
            return LtdRaffleEntryResult.Failed(
                _state.Series?.RemainingQuantity <= 0
                    ? LtdRaffleEntryErrorType.SoldOut
                    : LtdRaffleEntryErrorType.SeriesNotFound
            );
        }

        var snap = _catalogService.GetCatalogSnapshot(CatalogType.Normal);

        if (
            !snap.TryGetLtdProduct(_state.Series.Id, out var product)
            || !snap.OffersById.TryGetValue(product.OfferId, out var offer)
        )
            return LtdRaffleEntryResult.Failed(LtdRaffleEntryErrorType.None);

        // A hidden offer is not sold, limited or not.
        if (!offer.Visible)
            return LtdRaffleEntryResult.Failed(LtdRaffleEntryErrorType.SeriesNotFound);

        // The same club rule as a shop purchase: an LTD is an offer like any other.
        if (offer.RequiresClub && !await _grainFactory.HasActiveClubAsync(playerId, ct))
            return LtdRaffleEntryResult.Failed(LtdRaffleEntryErrorType.RequiresHabboClub);

        // Three reads of one wallet grain: sent together, they queue there instead of each
        // waiting for the previous round trip.
        var walletGrain = _grainFactory.GetPlayerWalletGrain(playerId);
        var creditsTask = walletGrain.GetAmountForCurrencyAsync(CurrencyKind.Credits, ct);
        var silverTask =
            offer.CostSilver > 0
                ? walletGrain.GetAmountForCurrencyAsync(CurrencyKind.Silver, ct)
                : Task.FromResult(0);
        var activityPointsTask = walletGrain.GetActivityPointsAsync(ct);

        await Task.WhenAll(creditsTask, silverTask, activityPointsTask);

        var credits = await creditsTask;
        var silver = await silverTask;
        var activityPoints = await activityPointsTask;

        // The client has no "not enough silver" alert; the balance packet's credits flag is the
        // nearest it draws, and the charge at the draw refuses a short silver balance anyway.
        var hasInsufficientCredits = offer.CostCredits > credits || offer.CostSilver > silver;
        var hasInsufficientActivityPoints =
            offer is { CostCurrency: > 0, ActivityPointType: not null }
            && activityPoints.GetValueOrDefault(offer.ActivityPointType.Value) < offer.CostCurrency;

        if (hasInsufficientCredits || hasInsufficientActivityPoints)
        {
            return LtdRaffleEntryResult.Failed(
                LtdRaffleEntryErrorType.InsufficientFunds,
                new CatalogBalanceFailure
                {
                    NotEnoughCredits = hasInsufficientCredits,
                    NotEnoughActivityPoints = hasInsufficientActivityPoints,
                    ActivityPointType = offer.ActivityPointType ?? 0,
                }
            );
        }

        var buffer =
            _state.Series.RaffleWindowSeconds > 0
                ? _state.Series.RaffleWindowSeconds
                : _config.LtdRaffle.DefaultBufferSeconds;

        // Every sale is a won entry, the raffle's and the ones after it, so the limit holds
        // for both.
        if (_config.LtdRaffle.LimitOnePerCustomer)
        {
            await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

            // The column is an int; compared with the PlayerId itself the query can not be
            // translated.
            var buyerId = (int)playerId;
            var alreadyWon = await dbCtx.LtdRaffleEntries.AnyAsync(
                e =>
                    e.SeriesEntityId == _state.Series.Id
                    && e.PlayerEntityId == buyerId
                    && e.Result == "won",
                ct
            );

            if (alreadyWon)
                return LtdRaffleEntryResult.Failed(LtdRaffleEntryErrorType.AlreadyWon);
        }

        // The hotel's plugins may refuse the entry (IPurchasePolicy), as any purchase; a sale won
        // is charged the offer's own price, so a refusal is all they decide here.
        var decision = await _policies.DecidePurchaseAsync(
            new PurchaseRequest(
                playerId,
                PurchaseKind.LimitedEdition,
                CatalogType.Normal,
                offer,
                1
            ),
            new PurchaseDecision
            {
                CostCredits = offer.CostCredits,
                CostSilver = offer.CostSilver,
                CostActivityPoints = offer.CostCurrency,
            },
            ct
        );

        if (!decision.Allowed)
            return LtdRaffleEntryResult.Refused(decision.Error, decision.Reason);

        if (buffer <= 0 || _state.RaffleFinished)
        {
            var instantWin = await TryFinalizeWinnerAsync(playerId, null, false, ct);
            return instantWin
                ? LtdRaffleEntryResult.Succeeded("instant")
                : LtdRaffleEntryResult.Failed(LtdRaffleEntryErrorType.SoldOut);
        }

        if (_state.CurrentBatchEntries.ContainsKey(playerId))
            return LtdRaffleEntryResult.Failed(LtdRaffleEntryErrorType.AlreadyInQueue);

        if (_state.CurrentBatchId == null)
        {
            _state.CurrentBatchId = Guid.NewGuid().ToString();
            _state.IsInBufferPeriod = true;
            _raffleTimer = this.RegisterGrainTimer<object?>(
                // The timer's token is not passed on: the draw disposes this timer, which
                // cancels that token, and a draw stopped there answers no one.
                static async (self, _) => await ((CatalogLtdRaffleGrain)self!).ExecuteRaffleAsync(),
                this,
                TimeSpan.FromSeconds(buffer),
                Timeout.InfiniteTimeSpan
            );

            // Deactivation draws the batch, so the grain stays loaded until its timer has run:
            // idle collection would otherwise end a window longer than the collection age early.
            DelayDeactivation(TimeSpan.FromSeconds(buffer) + DEACTIVATION_MARGIN);
        }

        if (!_state.IsInBufferPeriod)
            return LtdRaffleEntryResult.Failed(LtdRaffleEntryErrorType.RaffleProcessing);

        if (_state.CurrentBatchEntries.Count >= _config.LtdRaffle.MaxEntriesPerBatch)
            return LtdRaffleEntryResult.Failed(LtdRaffleEntryErrorType.RaffleProcessing);

        _state.CurrentBatchEntries[playerId] = await CalculateWeightAsync(playerId, ct);
        await PersistEntryAsync(playerId, _state.CurrentBatchId, ct);

        await _grainFactory.SendComposerToPlayerAsync(
            playerId,
            new LtdRaffleEnteredMessageComposer { ClassName = product.ClassName ?? "LTD" },
            CancellationToken.None
        );

        return LtdRaffleEntryResult.Succeeded(_state.CurrentBatchId);
    }

    /// <summary>
    /// Draws the running batch. Not cancellable: once the batch is taken every entrant is
    /// answered, won or lost, or their purchase window would wait on a result that never comes.
    /// </summary>
    private async Task ExecuteRaffleAsync()
    {
        var ct = CancellationToken.None;

        if (_state.CurrentBatchId == null || _state.CurrentBatchEntries.Count == 0)
        {
            _state.IsInBufferPeriod = false;
            return;
        }

        var batchId = _state.CurrentBatchId;
        var entries = _state.CurrentBatchEntries.ToList();

        _state.CurrentBatchId = null;
        _state.CurrentBatchEntries.Clear();
        _state.IsInBufferPeriod = false;
        _state.RaffleFinished = true;
        _raffleTimer?.Dispose();
        _raffleTimer = null;

        await PersistFinishedAsync();
        await ReloadSeriesAsync(ct);

        var winnersCount = Math.Min(entries.Count, _state.Series?.RemainingQuantity ?? 0);
        var winners = _config.LtdRaffle.UsePureRandom
            ? [.. entries.OrderBy(_ => Random.Shared.Next()).Take(winnersCount).Select(e => e.Key)]
            : SelectWeighted(entries, winnersCount);

        var loserIds = new List<int>();

        // Winners must be sequential (row lock + quantity decrement per winner)
        foreach (var entry in entries)
        {
            if (winners.Contains(entry.Key))
                await TryFinalizeWinnerAsync(entry.Key, batchId, true, ct);
            else
                loserIds.Add(entry.Key);
        }

        // Loser notifications go to different presence grains — parallelize
        if (loserIds.Count > 0)
        {
            await Task.WhenAll(
                loserIds.Select(id => NotifyLoserAsync(id, LtdRaffleResultType.Lost, ct))
            );
        }

        if (loserIds.Count > 0)
        {
            await using var db = await _dbCtxFactory.CreateDbContextAsync(CancellationToken.None);

            await db
                .LtdRaffleEntries.Where(e =>
                    e.BatchId == batchId && loserIds.Contains(e.PlayerEntityId)
                )
                .ExecuteUpdateAsync(u =>
                    u.SetProperty(e => e.Result, "lost")
                        .SetProperty(e => e.ProcessedAt, DateTime.UtcNow)
                );
        }

        await ReloadSeriesAsync(CancellationToken.None);
    }

    private async Task<bool> TryFinalizeWinnerAsync(
        int playerId,
        string? batchId,
        bool isRaffle,
        CancellationToken ct
    )
    {
        try
        {
            // Nothing is charged for a series that has run out.
            if (_state.Series is not { RemainingQuantity: > 0 })
                return false;

            var snap = _catalogService.GetCatalogSnapshot(CatalogType.Normal);

            // Nor for one the catalog no longer sells.
            if (
                !snap.TryGetLtdProduct(_state.SeriesId, out var prod)
                || !snap.OffersById.TryGetValue(prod.OfferId, out var offer)
            )
            {
                _logger.LogWarning(
                    "No catalog offer sells LTD series {SeriesId}; player {PlayerId} was not given one",
                    _state.SeriesId,
                    playerId
                );

                return false;
            }

            var purchase = await _grainFactory.BuyAsync(
                PlayerId.Parse(playerId),
                offer.ToDebitRequests(1),
                MovementCause.New(MovementCauses.CATALOG_LTD_RAFFLE, playerId, _state.SeriesId),
                cause => SellNextAsync(playerId, batchId, prod.FurniDefinitionId, cause, ct),
                _logger,
                ct
            );

            if (!purchase.Debit.Succeeded)
            {
                await NotifyLoserAsync(playerId, LtdRaffleResultType.Lost, ct);

                return false;
            }

            if (!purchase.IsBought)
                return false;

            if (purchase.Goods is { } sold)
            {
                // What is left, as the catalog page, the product offer and the next entrant see it.
                _catalogService.SetLtdRemaining(_state.SeriesId, sold.Remaining);

                if (_state.Series is { } held)
                    _state.Series = held with { RemainingQuantity = sold.Remaining };

                await _grainFactory.ListBoughtFurnitureAsync(
                    PlayerId.Parse(playerId),
                    sold.ItemId,
                    _logger
                );
            }

            if (isRaffle)
            {
                await _grainFactory.SendComposerToPlayerAsync(
                    playerId,
                    new LtdRaffleResultMessageComposer
                    {
                        ClassName = prod.ClassName ?? "LTD",
                        ResultCode = LtdRaffleResultType.Won,
                    },
                    CancellationToken.None
                );
            }
            else
            {
                await _grainFactory.SendComposerToPlayerAsync(
                    playerId,
                    new PurchaseOKMessageComposer { Offer = offer },
                    CancellationToken.None
                );
            }

            // A limited edition is a catalogue offer bought like any other, raffled or not, so
            // what counts catalogue purchases (HC Payday's spend) counts it too.
            _events.PublishCommitted(
                new PurchaseCompletedEvent
                {
                    PlayerId = PlayerId.Parse(playerId),
                    Kind = PurchaseKind.LimitedEdition,
                    CatalogType = CatalogType.Normal,
                    OfferId = offer.Id,
                    ProductCode = offer.LocalizationId,
                    Units = 1,
                    CostCredits = offer.CostCredits,
                    CostSilver = offer.CostSilver,
                    CostActivityPoints = offer.CostCurrency,
                    ActivityPointType = offer.ActivityPointType,
                    ItemIds = purchase.Goods is { } listed ? [listed.ItemId] : [],
                }
            );

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to finalize LTD raffle winner for player {PlayerId} in series {SeriesId}",
                playerId,
                _state.SeriesId
            );

            return false;
        }
    }

    /// <summary>
    /// Takes the next serial of the series and makes its item, in one transaction that closes the
    /// charge: a serial is never spent on nothing, nor a copy made without its serial. Null when
    /// none is left.
    /// </summary>
    private Task<SoldCopy?> SellNextAsync(
        int playerId,
        string? batchId,
        int definitionId,
        MovementCause cause,
        CancellationToken ct
    ) =>
        _dbCtxFactory.InTransactionAsync(
            async dbCtx =>
            {
                var series = await dbCtx
                    .LtdSeries.FromSqlRaw(
                        "SELECT * FROM ltd_series WHERE id = {0} FOR UPDATE",
                        _state.SeriesId
                    )
                    .OrderBy(x => x.Id)
                    .FirstOrDefaultAsync(ct);

                if (series is not { RemainingQuantity: > 0 })
                    return UnitOfWork.Rollback<SoldCopy?>(null);

                var serial = _config.LtdRaffle.RandomizeSerials
                    ? (await GetAvailableSerialsAsync(dbCtx, series))[
                        Random.Shared.Next(series.RemainingQuantity)
                    ]
                    : (series.TotalQuantity - series.RemainingQuantity) + 1;

                series.RemainingQuantity--;

                var entry =
                    batchId == null
                        ? null
                        : await dbCtx
                            .LtdRaffleEntries.OrderBy(e => e.Id)
                            .FirstOrDefaultAsync(
                                e => e.BatchId == batchId && e.PlayerEntityId == playerId,
                                ct
                            );

                // A sale after the raffle is a batch of one. It is written down like a raffle win,
                // or the next random serial could be one already handed out.
                if (entry == null)
                {
                    var now = DateTime.UtcNow;

                    entry = new LtdRaffleEntryEntity
                    {
                        SeriesEntityId = series.Id,
                        PlayerEntityId = playerId,
                        BatchId = batchId ?? Guid.NewGuid().ToString(),
                        EnteredAt = now,
                        Result = "won",
                    };

                    dbCtx.LtdRaffleEntries.Add(entry);
                }

                entry.Result = "won";
                entry.SerialNumber = serial;
                entry.ProcessedAt = DateTime.UtcNow;

                var made = await _custody.CreateInInventoryAsync(
                    dbCtx,
                    PlayerId.Parse(playerId),
                    [
                        new FurniToMake(
                            definitionId,
                            LimitedFurniture.ExtraData(serial, series.TotalQuantity)
                        ),
                    ],
                    cause,
                    ct
                );

                dbCtx.HandOverPaid(cause);

                return UnitOfWork.Commit<SoldCopy?>(
                    new SoldCopy(made[0].Id, series.RemainingQuantity)
                );
            },
            ct
        );

    /// <summary>One copy sold: its item, and how many of the series are left after it.</summary>
    private sealed record SoldCopy(int ItemId, int Remaining);

    private async Task<List<int>> GetAvailableSerialsAsync(TurboDbContext db, LtdSeriesEntity s)
    {
        var usedSerials = await db
            .LtdRaffleEntries.Where(e =>
                e.SeriesEntityId == s.Id && e.Result == "won" && e.SerialNumber != null
            )
            .Select(e => e.SerialNumber!.Value)
            .ToListAsync();

        return [.. Enumerable.Range(1, s.TotalQuantity).Except(usedSerials)];
    }

    private async Task<double> CalculateWeightAsync(int playerId, CancellationToken ct)
    {
        var cfg = _config.LtdRaffle;
        var player = PlayerId.Parse(playerId);
        var playerGrain = _grainFactory.GetPlayerGrain(player);

        // Each count is asked of what owns it, and only when it counts: the friends of the
        // messenger, the badges of the badge grain, the rooms of the navigator's cached count, the
        // furni of the inventory. None waits on another, so they are read side by side.
        var summaryTask = playerGrain.GetSummaryAsync(ct);
        var profileTask = playerGrain.GetExtendedProfileSnapshotAsync(ct);
        var friendCountTask = CountIfEnabledAsync(cfg.FriendCount, () =>
            _grainFactory.GetPlayerMessengerGrain(player).GetFriendCountAsync(ct)
        );
        var badgeCountTask = CountIfEnabledAsync(cfg.BadgeCount, () =>
            _grainFactory.GetPlayerBadgeGrain(player).GetBadgeCountAsync(ct)
        );
        var roomCountTask = CountIfEnabledAsync(cfg.RoomCount, () =>
            _navigatorProvider.GetRoomCountForOwnerAsync(player, ct)
        );
        var furniCountTask = CountIfEnabledAsync(cfg.FurnitureCount, () =>
            _grainFactory.GetInventoryGrain(player).GetOwnedFurnitureCountAsync(ct)
        );

        await Task.WhenAll(
            summaryTask,
            profileTask,
            friendCountTask,
            badgeCountTask,
            roomCountTask,
            furniCountTask
        );

        var summary = await summaryTask;
        var profile = await profileTask;
        var weight = cfg.BaseWeight;

        if (cfg.BadgeCount.Enabled)
            weight += Math.Min(
                await badgeCountTask * cfg.BadgeCount.BonusPerUnit,
                cfg.BadgeCount.MaxBonus
            );

        if (cfg.RoomCount.Enabled)
            weight += Math.Min(
                await roomCountTask * cfg.RoomCount.BonusPerUnit,
                cfg.RoomCount.MaxBonus
            );

        if (cfg.FurnitureCount.Enabled)
            weight += Math.Min(
                await furniCountTask * cfg.FurnitureCount.BonusPerUnit,
                cfg.FurnitureCount.MaxBonus
            );

        if (cfg.AccountAgeDays.Enabled)
            weight += Math.Min(
                (DateTime.UtcNow - summary.CreatedAt).Days * cfg.AccountAgeDays.BonusPerUnit,
                cfg.AccountAgeDays.MaxBonus
            );

        if (cfg.AchievementScore.Enabled)
            weight += Math.Min(
                profile.AchievementScore * cfg.AchievementScore.BonusPerUnit,
                cfg.AchievementScore.MaxBonus
            );

        if (cfg.FriendCount.Enabled)
            weight += Math.Min(
                await friendCountTask * cfg.FriendCount.BonusPerUnit,
                cfg.FriendCount.MaxBonus
            );

        if (cfg.RespectsReceived.Enabled)
            weight += Math.Min(
                profile.StarGemCount * cfg.RespectsReceived.BonusPerUnit,
                cfg.RespectsReceived.MaxBonus
            );

        return weight;
    }

    /// <summary>The count <paramref name="count"/> reads, or 0 without asking when the criterion is off.</summary>
    private static Task<int> CountIfEnabledAsync(
        WeightCriterion criterion,
        Func<Task<int>> count
    ) => criterion.Enabled ? count() : Task.FromResult(0);

    private static HashSet<int> SelectWeighted(List<KeyValuePair<int, double>> entries, int count)
    {
        var winners = new HashSet<int>();
        var pool = entries.ToList();

        for (var i = 0; i < count && pool.Count > 0; i++)
        {
            var total = pool.Sum(e => e.Value);
            var roll = Random.Shared.NextDouble() * total;
            var current = 0.0;

            foreach (var entry in pool)
            {
                current += entry.Value;

                if (roll <= current)
                {
                    winners.Add(entry.Key);
                    pool.Remove(entry);
                    break;
                }
            }
        }

        return winners;
    }

    public async Task ReloadSeriesAsync(CancellationToken ct)
    {
        await using var db = await _dbCtxFactory.CreateDbContextAsync(ct);

        var entity = await db
            .LtdSeries.AsNoTracking()
            .OrderBy(s => s.Id)
            .FirstOrDefaultAsync(s => s.Id == _state.SeriesId, ct);

        // A series taken away is gone here too: nobody else is taken in, and a batch being
        // gathered draws no winner.
        _state.Series = entity?.ToSnapshot();
    }

    private async Task PersistFinishedAsync()
    {
        await using var db = await _dbCtxFactory.CreateDbContextAsync();

        await db
            .LtdSeries.Where(s => s.Id == _state.SeriesId)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.IsRaffleFinished, true));
    }

    private async Task NotifyLoserAsync(
        int playerId,
        LtdRaffleResultType resultCode,
        CancellationToken ct
    )
    {
        var className =
            _state.Series is { } series
            && _catalogService
                .GetCatalogSnapshot(CatalogType.Normal)
                .TryGetLtdProduct(series.Id, out var product)
                ? product.ClassName
                : null;

        await _grainFactory.SendComposerToPlayerAsync(
            playerId,
            new LtdRaffleResultMessageComposer
            {
                ClassName = className ?? "LTD",
                ResultCode = resultCode,
            },
            ct
        );
    }

    private async Task PersistEntryAsync(int playerId, string batchId, CancellationToken ct)
    {
        await using var db = await _dbCtxFactory.CreateDbContextAsync(ct);

        db.LtdRaffleEntries.Add(
            new LtdRaffleEntryEntity
            {
                SeriesEntityId = _state.SeriesId,
                PlayerEntityId = playerId,
                BatchId = batchId,
                EnteredAt = DateTime.UtcNow,
                Result = "pending",
            }
        );

        await db.SaveChangesAsync(ct);
    }

    public Task<LtdSeriesSnapshot?> GetSeriesSnapshotAsync(CancellationToken ct) =>
        Task.FromResult(_state.Series);

    public async Task ForceRunRaffleAsync(CancellationToken ct)
    {
        _raffleTimer?.Dispose();
        await ExecuteRaffleAsync();
    }
}
