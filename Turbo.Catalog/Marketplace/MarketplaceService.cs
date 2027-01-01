using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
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
using Turbo.Database.Movements;
using Turbo.Furniture.Custody;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Marketplace;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Inventory.Factories;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Vault;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Movements.Enums;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Trading;
using Turbo.Primitives.Trading.Enums;
using Turbo.Primitives.Vault.Enums;

namespace Turbo.Catalog.Marketplace;

/// <summary>
/// The marketplace (<see cref="IMarketplaceService"/>), kept in <c>marketplace_offers</c>. Posting
/// takes the items out of the seller's inventory (their rows go) and keeps each as an offer row
/// with the item's definition and extra data; taking an offer back or buying it gives a new row
/// of the same back. A purchase claims its row with one conditional update (open and unexpired),
/// so two buyers never get one offer: the later one is refunded and offered the next cheapest of
/// the kind, as Flash's <c>MarketPlaceLogic.onBuyResult</c> expects.
/// Every move names its offer: a listing's movements and the item a sale or a take-back gives
/// carry the offer id as their cause ref (docs/movements.md "The marketplace").
/// </summary>
public sealed class MarketplaceService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IOptions<CatalogConfig> config,
    IPlayerTradePolicy tradePolicy,
    IPlayerSafetyLockService safetyLock,
    IGrainFactory grainFactory,
    IFurnitureDefinitionProvider definitions,
    IInventoryFurnitureLoader furnitureLoader,
    TimeProvider time,
    IAssetMovementRecorder movements,
    IFurnitureCustody custody,
    ILogger<MarketplaceService> logger
) : IMarketplaceService
{
    /// <summary>Days of price history a stats answer covers: 30 in both official captures (2026-10-13).</summary>
    public const int HISTORY_DAYS = 30;

    /// <summary>The wallet reference a sale's revenue is paid under: one receipt per offer.</summary>
    public const string REDEEM_REFERENCE_PREFIX = "marketplace:";

    /// <summary>A sale's revenue: credits, held on its offer between the sale and the redeem.</summary>
    private static readonly AssetRef REVENUE = new(AssetKind.Currency, 0, 0, CurrencyKind.Credits);

    private readonly MarketplaceConfig _config = config.Value.Marketplace;

    public async Task<MarketplaceOfferPage> SearchOffersAsync(
        int minPrice,
        int maxPrice,
        string query,
        int sortType,
        bool combineUniques,
        MarketplaceOfferSourceType source,
        CancellationToken ct
    )
    {
        var now = Now();
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var offers = OpenOffers(dbCtx, now);

        if (minPrice >= 0)
            offers = offers.Where(x => x.Price >= minPrice);

        if (maxPrice >= 0)
            offers = offers.Where(x => x.Price <= maxPrice);

        // The server knows a furni by its class name only (the names players read are in the
        // client's furnidata), so a search matches that.
        if (!string.IsNullOrWhiteSpace(query))
            offers = offers.Where(x =>
                EF.Functions.Like(
                    x.FurnitureDefinitionEntity!.Name,
                    $"%{EscapeLike(query.Trim())}%",
                    "\\"
                )
            );

        var rows = await offers.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);
        var averages = await AveragePricesAsync(dbCtx, now, ct).ConfigureAwait(false);
        var soldToday = await SoldTodayAsync(dbCtx, now, ct).ConfigureAwait(false);

        var groups = rows.Select(row => (Row: row, Offer: Describe(row, now)))
            .Where(x => x.Offer is not null && IsOfSource(x.Offer, source))
            .GroupBy(x => GroupKey(x.Row, x.Offer!, combineUniques))
            .Select(group =>
            {
                var cheapest = group.OrderBy(x => x.Row.Price).ThenBy(x => x.Row.Id).First();

                return (
                    DefinitionId: cheapest.Row.FurnitureDefinitionEntityId,
                    Offer: cheapest.Offer! with
                    {
                        AveragePrice = averages.GetValueOrDefault(
                            cheapest.Row.FurnitureDefinitionEntityId
                        ),
                        OfferCount = group.Count(),
                    }
                );
            })
            .ToList();

        IEnumerable<(int DefinitionId, MarketplaceOfferSnapshot Offer)> sorted = sortType switch
        {
            2 => groups.OrderBy(x => x.Offer.Price),
            3 => groups.OrderByDescending(x => soldToday.GetValueOrDefault(x.DefinitionId)),
            4 => groups.OrderBy(x => soldToday.GetValueOrDefault(x.DefinitionId)),
            5 => groups.OrderByDescending(x => x.Offer.OfferCount),
            6 => groups.OrderBy(x => x.Offer.OfferCount),
            _ => groups.OrderByDescending(x => x.Offer.Price),
        };

        return new MarketplaceOfferPage(
            [.. sorted.Take(Math.Max(0, _config.OfferListLimit)).Select(x => x.Offer)],
            groups.Count
        );
    }

    public async Task<MarketplaceOwnOffers> GetOwnOffersAsync(
        PlayerId player,
        int category,
        CancellationToken ct
    )
    {
        var now = Now();
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var own = dbCtx
            .MarketplaceOffers.AsNoTracking()
            .Where(x => x.PlayerEntityId == player.Value);

        // A private sale's revenue waits with the rest; its offer is on the private pages only.
        var creditsWaiting = await own.Where(x =>
                x.State == MarketplaceOfferEntity.STATE_SOLD && !x.CreditsRedeemed
            )
            .SumAsync(x => x.Revenue, ct)
            .ConfigureAwait(false);

        own = own.Where(x => x.RecipientPlayerEntityId == null);

        var rows = category switch
        {
            (int)MarketplaceOfferStatus.Sold => own.Where(x =>
                x.State == MarketplaceOfferEntity.STATE_SOLD && !x.HistoryCleared
            ),
            (int)MarketplaceOfferStatus.Expired => own.Where(x =>
                x.State == MarketplaceOfferEntity.STATE_OPEN && x.ExpiresAt <= now
            ),
            _ => own.Where(x => x.State == MarketplaceOfferEntity.STATE_OPEN && x.ExpiresAt > now),
        };

        var list = await rows.OrderByDescending(x => x.Id)
            .Take(Math.Max(0, _config.OfferListLimit))
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var averages = await AveragePricesAsync(dbCtx, now, ct).ConfigureAwait(false);

        return new MarketplaceOwnOffers(
            [
                .. list.Select(row =>
                        Describe(row, now) is { } offer
                            ? offer with
                            {
                                AveragePrice = averages.GetValueOrDefault(
                                    row.FurnitureDefinitionEntityId
                                ),
                            }
                            : null
                    )
                    .OfType<MarketplaceOfferSnapshot>(),
            ],
            creditsWaiting
        );
    }

    public async Task<MarketplaceItemStatsSnapshot> GetItemStatsAsync(
        int category,
        int furniTypeId,
        string? extraData,
        CancellationToken ct
    )
    {
        var now = Now();
        var definition = definitions.TryGetDefinitionBySprite(
            category == 2 ? ProductType.Wall : ProductType.Floor,
            furniTypeId
        );

        var empty = new MarketplaceItemStatsSnapshot
        {
            AveragePrice = 0,
            OfferCount = 0,
            HistoryLength = HISTORY_DAYS,
            Days = [],
            FurniCategoryId = category,
            FurniTypeId = furniTypeId,
            LowestCurrentPrice = 0,
            SuggestedPrice = 0,
        };

        if (definition is null)
            return empty;

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var open = (
            await OpenOffers(dbCtx, now)
                .AsNoTracking()
                .Where(x => x.FurnitureDefinitionEntityId == definition.Id)
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            .Select(row => Describe(row, now))
            .OfType<MarketplaceOfferSnapshot>()
            .Where(x => category != 3 || x.FurniType == MarketplaceFurniType.Unique)
            .Where(x => string.IsNullOrEmpty(extraData) || x.ExtraData == extraData)
            .ToList();

        var today = Today(now);
        var since = today.AddDays(-HISTORY_DAYS);
        // A poster's history is its own (official capture 18:34: GetMarketplaceItemStats(2, 4001,
        // "2005")), a limited edition's that of the limited ones.
        var sales = (
            await dbCtx
                .MarketplaceOffers.AsNoTracking()
                .Where(x =>
                    x.FurnitureDefinitionEntityId == definition.Id
                    && x.State == MarketplaceOfferEntity.STATE_SOLD
                    && x.RecipientPlayerEntityId == null
                    && x.SoldAt >= since
                )
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            .Where(x =>
                Describe(x, now) is { } sold
                && (category != 3 || sold.FurniType == MarketplaceFurniType.Unique)
                && (string.IsNullOrEmpty(extraData) || sold.ExtraData == extraData)
            )
            .Select(x => new { x.Price, SoldAt = x.SoldAt!.Value })
            .ToList();

        // Days before today with sales, oldest first; today is still trading and not shown
        // (both official captures end at day -1).
        var days = sales
            .Where(x => x.SoldAt < today)
            .GroupBy(x => (int)Math.Floor((x.SoldAt - today).TotalDays))
            .OrderBy(x => x.Key)
            .Select(x => new MarketplaceDayStats
            {
                DayOffset = x.Key,
                AveragePrice = (int)Math.Round(x.Average(y => y.Price)),
                SoldAmount = x.Count(),
            })
            .ToImmutableArray();

        var periodStart = now.AddDays(-_config.AveragePricePeriod);
        var inPeriod = sales.Where(x => x.SoldAt >= periodStart).ToList();
        var average = inPeriod.Count > 0 ? (int)Math.Round(inPeriod.Average(x => x.Price)) : 0;
        var lowest = open.Count > 0 ? open.Min(x => x.Price) : 0;

        return empty with
        {
            AveragePrice = average,
            OfferCount = open.Count,
            Days = days,
            LowestCurrentPrice = lowest,
            // The lowest open price, or the average when nothing is offered: all four official
            // captures (2026-10-13: 15/15, 99999 with no sales, 99 against an average of 568,
            // and 7 for a poster with no offers).
            SuggestedPrice = lowest > 0 ? lowest : average,
        };
    }

    public async Task<ImmutableArray<MarketplacePublicStatsSnapshot>> GetPublicStatsAsync(
        ProductType productType,
        ImmutableArray<string> itemNames,
        CancellationToken ct
    )
    {
        if (!_config.Enabled)
            return [];

        // The name as it was asked for, by definition; a name asked twice answers once.
        var asked = new Dictionary<int, string>();

        foreach (var name in itemNames)
        {
            if (
                definitions.TryGetDefinitionByName(name) is { } definition
                && definition.ProductType == productType
            )
                asked.TryAdd(definition.Id, name);
        }

        if (asked.Count == 0)
            return [];

        var now = Now();
        var today = Today(now);
        var since = today.AddDays(-HISTORY_DAYS);
        var ids = asked.Keys.ToList();
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        // Every public offer of these furni the figures count: listed or sold within the history,
        // or open now.
        var offers = await dbCtx
            .MarketplaceOffers.AsNoTracking()
            .Where(x =>
                ids.Contains(x.FurnitureDefinitionEntityId)
                && x.RecipientPlayerEntityId == null
                && (
                    x.CreatedAt >= since
                    || x.SoldAt >= since
                    || (x.State == MarketplaceOfferEntity.STATE_OPEN && x.ExpiresAt > now)
                )
            )
            .Select(x => new
            {
                DefinitionId = x.FurnitureDefinitionEntityId,
                x.State,
                x.Price,
                x.CreatedAt,
                x.SoldAt,
                x.ExpiresAt,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var byDefinition = offers.ToLookup(x => x.DefinitionId);
        var periodStart = now.AddDays(-_config.AveragePricePeriod);

        return
        [
            .. asked.Select(pair =>
            {
                var rows = byDefinition[pair.Key].ToList();
                var sales = rows.Where(x =>
                        x.State == MarketplaceOfferEntity.STATE_SOLD && x.SoldAt >= since
                    )
                    .Select(x => new { x.Price, Day = DayOffset(x.SoldAt!.Value, today) })
                    .ToLookup(x => x.Day, x => x.Price);
                var listed = rows.Where(x => x.CreatedAt >= since)
                    .ToLookup(x => DayOffset(x.CreatedAt, today));
                var open = rows.Where(x =>
                        x.State == MarketplaceOfferEntity.STATE_OPEN && x.ExpiresAt > now
                    )
                    .ToList();
                var inPeriod = rows.Where(x =>
                        x.State == MarketplaceOfferEntity.STATE_SOLD && x.SoldAt >= periodStart
                    )
                    .ToList();

                return new MarketplacePublicStatsSnapshot
                {
                    Item = pair.Value,
                    StatsDate = today,
                    // Today is still trading: it is the figures beside the history, not a day
                    // of it (Habbo's history ends at day -1, 2026-12-13).
                    History =
                    [
                        .. sales
                            .Select(x => x.Key)
                            .Union(listed.Select(x => x.Key))
                            .Where(day => day < 0)
                            .Order()
                            .Select(day => new MarketplacePublicDayStats
                            {
                                DayOffset = day,
                                AveragePrice = sales[day].Any()
                                    ? (int)Math.Round(sales[day].Average())
                                    : 0,
                                SoldItems = sales[day].Count(),
                                CreditSum = sales[day].Sum(),
                                OpenOffers = listed[day].Count(),
                            }),
                    ],
                    SoldItemCount = sales[0].Count(),
                    CreditSum = sales[0].Sum(),
                    AveragePrice =
                        inPeriod.Count > 0 ? (int)Math.Round(inPeriod.Average(x => x.Price)) : 0,
                    TotalOpenOffers = listed[0].Count(),
                    CurrentOpenOffers = open.Count,
                    CurrentPrice = open.Count > 0 ? open.Min(x => x.Price) : 0,
                    HistoryLimitInDays = HISTORY_DAYS,
                };
            }),
        ];
    }

    /// <summary>The day a moment falls on, counted from today: 0 today, -1 yesterday.</summary>
    private static int DayOffset(DateTime moment, DateTime today) =>
        (int)Math.Floor((moment - today).TotalDays);

    public async Task<MarketplaceCanMakeOffer> CanMakeOfferAsync(
        PlayerId player,
        CancellationToken ct
    )
    {
        var tokens = await TokensAsync(player, ct).ConfigureAwait(false);

        if (!_config.Enabled)
            return new MarketplaceCanMakeOffer(
                MarketplaceCanMakeOfferCode.NoTradingPrivilege,
                tokens
            );

        switch (await TradeStandingAsync(player, ct).ConfigureAwait(false))
        {
            case TradeStandingType.Locked:
                return new MarketplaceCanMakeOffer(
                    MarketplaceCanMakeOfferCode.NoTradingPrivilege,
                    tokens
                );
            case TradeStandingType.NoPass or TradeStandingType.ReceiveOnly:
                return new MarketplaceCanMakeOffer(
                    MarketplaceCanMakeOfferCode.NoTradingPass,
                    tokens
                );
        }

        if (TokensUsed && tokens <= 0)
            return new MarketplaceCanMakeOffer(MarketplaceCanMakeOfferCode.NoTokens, 0);

        return new MarketplaceCanMakeOffer(MarketplaceCanMakeOfferCode.Allowed, tokens);
    }

    public Task<MarketplaceMakeOfferCode> MakeOfferAsync(
        PlayerId player,
        int price,
        ImmutableArray<int> itemRefs,
        CancellationToken ct
    ) => PostAsync(player, price, itemRefs, null, ct);

    public Task<MarketplaceMakeOfferCode> MakePrivateOfferAsync(
        PlayerId player,
        int price,
        ImmutableArray<int> itemRefs,
        PlayerId recipient,
        CancellationToken ct
    ) => PostAsync(player, price, itemRefs, recipient, ct);

    /// <summary>
    /// A posting, public or for <paramref name="recipient"/> alone: the same items, prices,
    /// tokens and standing either way, and a private one only to a friend.
    /// </summary>
    private async Task<MarketplaceMakeOfferCode> PostAsync(
        PlayerId player,
        int price,
        ImmutableArray<int> itemRefs,
        PlayerId? recipient,
        CancellationToken ct
    )
    {
        if (!_config.Enabled)
            return MarketplaceMakeOfferCode.Disabled;

        // Flash hides the sell button of a safety locked account (FurniView.as:523); a posting
        // that comes anyway is refused with the lock's own result.
        if (await safetyLock.IsLockedAsync(player, ct).ConfigureAwait(false))
            return MarketplaceMakeOfferCode.SafetyLocked;

        // Build 116 lists the seller's friends and refuses anyone else itself; the server holds
        // a made-up recipient to the same.
        if (
            recipient is { } to
            && (
                to.Value <= 0
                || to == player
                || !await grainFactory
                    .GetPlayerMessengerGrain(player)
                    .IsFriendAsync(to, ct)
                    .ConfigureAwait(false)
            )
        )
            return MarketplaceMakeOfferCode.NotAFriend;

        // A floor item's ref is its id negated, a wall item's its id (FurnitureItemSerializer.WriteHead).
        var itemIds = itemRefs.Select(x => Math.Abs(x)).Where(x => x > 0).Distinct().ToList();

        if (itemIds.Count > _config.MaxItemsPerOffer)
            return MarketplaceMakeOfferCode.TooManyItems;

        if (
            itemIds.Count == 0
            || price < _config.OfferMinPrice
            || price > _config.OfferMaxPrice
            || await TradeStandingAsync(player, ct).ConfigureAwait(false)
                is not TradeStandingType.Full
        )
            return MarketplaceMakeOfferCode.TechnicalError;

        if (TokensUsed && await TokensAsync(player, ct).ConfigureAwait(false) < itemIds.Count)
            return MarketplaceMakeOfferCode.TechnicalError;

        var inventory = grainFactory.GetInventoryGrain(player);
        var items = await inventory
            .GetItemSnapshotsAsync(
                [.. itemIds.Select(x => (Primitives.Rooms.Object.RoomObjectId)x)],
                ct
            )
            .ConfigureAwait(false);

        // One posting is one kind of furni (Flash offers the items of one inventory group).
        if (
            items.Length != itemIds.Count
            || items.Any(x => !x.Definition.IsSellable || x.Definition.Id != items[0].Definition.Id)
        )
            return MarketplaceMakeOfferCode.TechnicalError;

        var now = Now();
        // One listing, one operation: the items leave the inventory together, in one
        // transaction and one removal the client is sent, then each becomes its offer. Taken one
        // at a time, an item gone in between was skipped, and each sent a removal of its own.
        var cause = MovementCause.New(MovementCauses.MARKET_LIST, player.Value);
        var taken = await inventory
            .ConsumeAllFurnitureAsync([.. items.Select(x => x.ItemId)], cause, ct)
            .ConfigureAwait(false);

        if (taken.IsDefaultOrEmpty)
            return MarketplaceMakeOfferCode.TechnicalError;

        var rows = new List<MarketplaceOfferEntity>(taken.Length);

        foreach (var consumed in taken)
        {
            rows.Add(
                new MarketplaceOfferEntity
                {
                    PlayerEntityId = player.Value,
                    FurnitureDefinitionEntityId = consumed.Definition.Id,
                    ListedFurnitureId = consumed.ItemId.Value,
                    ExtraData = consumed.ExtraData,
                    Price = price,
                    State = MarketplaceOfferEntity.STATE_OPEN,
                    ExpiresAt = now.AddHours(_config.ExpirationHours),
                    Revenue = Revenue(price),
                    RecipientPlayerEntityId = recipient?.Value,
                }
            );
        }

        try
        {
            await dbCtxFactory
                .InTransactionAsync(
                    async dbCtx =>
                    {
                        dbCtx.MarketplaceOffers.AddRange(rows);

                        // The offer ids the movements name exist once the rows are inserted.
                        await dbCtx.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);

                        movements.Record(
                            dbCtx,
                            Listed(cause.StartingAt(taken.Length), taken, rows, now)
                        );

                        if (TokensUsed)
                            await dbCtx
                                .MarketplaceTokens.Where(x => x.PlayerEntityId == player.Value)
                                .ExecuteUpdateAsync(
                                    u => u.SetProperty(x => x.Tokens, x => x.Tokens - rows.Count),
                                    CancellationToken.None
                                )
                                .ConfigureAwait(false);

                        return UnitOfWork.Commit(true);
                    },
                    CancellationToken.None
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Marketplace offers of player {PlayerId} could not be saved; giving the {Count} items back",
                player.Value,
                rows.Count
            );

            var giveBack = cause.ForRefund();

            for (var i = 0; i < rows.Count; i++)
                await GiveItemAsync(player, rows[i], giveBack.StartingAt(i)).ConfigureAwait(false);

            return MarketplaceMakeOfferCode.TechnicalError;
        }

        return MarketplaceMakeOfferCode.Success;
    }

    public async Task<bool> BuyTokensAsync(PlayerId player, CancellationToken ct)
    {
        if (!_config.Enabled || !TokensUsed)
            return false;

        var debits = new List<WalletDebitRequest>();

        if (_config.TokenBatchPrice > 0)
            debits.Add(
                new WalletDebitRequest
                {
                    CurrencyKind = CurrencyKind.Credits,
                    Amount = _config.TokenBatchPrice,
                }
            );

        var purchase = await grainFactory
            .BuyAsync(
                player,
                debits,
                MovementCause.New(MovementCauses.MARKET_TOKENS, player.Value),
                cause => AddTokensAsync(player, cause, ct),
                logger,
                ct
            )
            .ConfigureAwait(false);

        return purchase.IsBought;
    }

    private async Task<string?> AddTokensAsync(
        PlayerId player,
        MovementCause cause,
        CancellationToken ct
    ) =>
        await dbCtxFactory
            .InTransactionAsync(
                async dbCtx =>
                {
                    var updated = await dbCtx
                        .MarketplaceTokens.Where(x => x.PlayerEntityId == player.Value)
                        .ExecuteUpdateAsync(
                            u =>
                                u.SetProperty(
                                    x => x.Tokens,
                                    x => x.Tokens + _config.TokenBatchSize
                                ),
                            ct
                        )
                        .ConfigureAwait(false);

                    if (updated == 0)
                        dbCtx.MarketplaceTokens.Add(
                            new MarketplaceTokenEntity
                            {
                                PlayerEntityId = player.Value,
                                Tokens = _config.TokenBatchSize,
                            }
                        );

                    dbCtx.HandOverPaid(cause);

                    return UnitOfWork.Commit(cause.OperationId);
                },
                ct
            )
            .ConfigureAwait(false);

    public async Task<bool> CancelOfferAsync(PlayerId player, int offerId, CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var row = await dbCtx
            .MarketplaceOffers.AsNoTracking()
            .FirstOrDefaultAsync(
                x =>
                    x.Id == offerId
                    && x.PlayerEntityId == player.Value
                    && x.State == MarketplaceOfferEntity.STATE_OPEN,
                ct
            )
            .ConfigureAwait(false);

        if (row is null)
            return false;

        var cause = MovementCause.New(MovementCauses.MARKET_CANCEL, player.Value, offerId);

        // The delete is the claim: a buyer who got there first leaves nothing to delete. The
        // item leaves its offer with it (seq 0).
        var deleted = await dbCtxFactory
            .InTransactionAsync(
                async claimCtx =>
                {
                    var count = await claimCtx
                        .MarketplaceOffers.Where(x =>
                            x.Id == offerId && x.State == MarketplaceOfferEntity.STATE_OPEN
                        )
                        .ExecuteDeleteAsync(CancellationToken.None)
                        .ConfigureAwait(false);

                    if (count == 0)
                        return UnitOfWork.Rollback(false);

                    movements.Record(claimCtx, Claimed(cause, row, 0, 0, Now()));

                    return UnitOfWork.Commit(true);
                },
                CancellationToken.None
            )
            .ConfigureAwait(false);

        if (!deleted)
            return false;

        await GiveItemAsync(player, row, cause.StartingAt(1)).ConfigureAwait(false);

        return true;
    }

    public async Task<MarketplaceBuyResult> BuyOfferAsync(
        PlayerId player,
        int offerId,
        CancellationToken ct
    )
    {
        var now = Now();
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var row = await dbCtx
            .MarketplaceOffers.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == offerId, ct)
            .ConfigureAwait(false);

        // A private offer is its recipient's to buy, from the private page.
        if (!_config.Enabled || row is null || row.RecipientPlayerEntityId is not null)
            return new MarketplaceBuyResult(MarketplaceBuyResultCode.SoldOut, 0, 0, offerId);

        if (row.State != MarketplaceOfferEntity.STATE_OPEN || row.ExpiresAt <= now)
            return await NextOfferAsync(dbCtx, row, now, ct).ConfigureAwait(false);

        return await PurchaseAsync(player, row, now, ct).ConfigureAwait(false) switch
        {
            Purchase.Bought => new MarketplaceBuyResult(
                MarketplaceBuyResultCode.Bought,
                offerId,
                row.Price,
                offerId
            ),
            Purchase.CouldNotPay => new MarketplaceBuyResult(
                MarketplaceBuyResultCode.NotEnoughCredits,
                0,
                0,
                offerId
            ),
            _ => await NextOfferAsync(dbCtx, row, now, ct).ConfigureAwait(false),
        };
    }

    public async Task<MarketplaceBuyResultCode> BuyPrivateOfferAsync(
        PlayerId player,
        int offerId,
        CancellationToken ct
    )
    {
        var now = Now();
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var row = await dbCtx
            .MarketplaceOffers.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == offerId, ct)
            .ConfigureAwait(false);

        if (
            !_config.Enabled
            || row is null
            || row.RecipientPlayerEntityId != player.Value
            || row.State != MarketplaceOfferEntity.STATE_OPEN
        )
            return MarketplaceBuyResultCode.SoldOut;

        // No next offer to point to: a private offer is the one there is.
        return await PurchaseAsync(player, row, now, ct).ConfigureAwait(false) switch
        {
            Purchase.Bought => MarketplaceBuyResultCode.Bought,
            Purchase.CouldNotPay => MarketplaceBuyResultCode.NotEnoughCredits,
            _ => MarketplaceBuyResultCode.SoldOut,
        };
    }

    /// <summary>
    /// The buyer pays; then one transaction claims the row, with one conditional update (open, and
    /// unexpired for a public offer or made to the buyer for a private one), and makes the item
    /// theirs. So two buyers never get one offer, the later one is refunded, and an offer is never
    /// sold without its item. The seller's revenue then waits.
    /// </summary>
    private async Task<Purchase> PurchaseAsync(
        PlayerId buyer,
        MarketplaceOfferEntity row,
        DateTime now,
        CancellationToken ct
    )
    {
        if (definitions.TryGetDefinition(row.FurnitureDefinitionEntityId) is null)
        {
            logger.LogError(
                "Marketplace offer {OfferId} cannot be sold to player {PlayerId}: definition {DefinitionId} is missing",
                row.Id,
                buyer.Value,
                row.FurnitureDefinitionEntityId
            );

            return Purchase.Lost;
        }

        var purchase = await grainFactory
            .BuyAsync(
                buyer,
                [
                    new WalletDebitRequest
                    {
                        CurrencyKind = CurrencyKind.Credits,
                        Amount = row.Price,
                    },
                ],
                MovementCause.New(MovementCauses.MARKET_BUY, buyer.Value, row.Id),
                cause => ClaimAsync(buyer, row, now, cause, ct),
                logger,
                ct
            )
            .ConfigureAwait(false);

        if (!purchase.Debit.Succeeded)
            return Purchase.CouldNotPay;

        if (!purchase.IsBought)
            return Purchase.Lost;

        if (purchase.Goods is { } bought)
            await grainFactory
                .ListBoughtFurnitureAsync(buyer, bought.Id, logger)
                .ConfigureAwait(false);

        // The seller's revenue now waits in the earnings vault; an online seller gets Flash's
        // "notification.earning.new" (VaultController.as:139). Inference: the official client
        // capture shows this notification for achievement earnings (category 2), none recorded for a sale.
        await grainFactory
            .TrySendComposerToPlayerAsync(
                row.PlayerEntityId,
                new IncomeRewardNotificationMessageComposer
                {
                    RewardCategory = VaultRewardCategoryType.Marketplace,
                },
                CancellationToken.None
            )
            .ConfigureAwait(false);

        return Purchase.Bought;
    }

    /// <summary>The sale itself, in one transaction; null when the offer went to somebody else.</summary>
    private Task<CustodyFurni?> ClaimAsync(
        PlayerId buyer,
        MarketplaceOfferEntity row,
        DateTime now,
        MovementCause cause,
        CancellationToken ct
    )
    {
        var offerId = row.Id;
        var revenue = Revenue(row.Price);

        return dbCtxFactory.InTransactionAsync(
            async claimCtx =>
            {
                var count = await claimCtx
                    .MarketplaceOffers.Where(x =>
                        x.Id == offerId
                        && x.State == MarketplaceOfferEntity.STATE_OPEN
                        && (
                            (x.RecipientPlayerEntityId == null && x.ExpiresAt > now)
                            || x.RecipientPlayerEntityId == buyer.Value
                        )
                    )
                    .ExecuteUpdateAsync(
                        u =>
                            u.SetProperty(x => x.State, MarketplaceOfferEntity.STATE_SOLD)
                                .SetProperty(x => x.BuyerPlayerEntityId, buyer.Value)
                                .SetProperty(x => x.SoldAt, now)
                                .SetProperty(x => x.Revenue, revenue),
                        ct
                    )
                    .ConfigureAwait(false);

                if (count == 0)
                    return UnitOfWork.Rollback<CustodyFurni?>(null);

                // The claim moves three things after the price (seq 0): the item off its offer
                // (seq 1), the price onto it (seq 2) and the fee off it (seq 3), so it holds the
                // seller's revenue until redeemed. The buyer's item is seq 4.
                var claim = Claimed(cause, row, row.Price, revenue, now);

                movements.Record(claimCtx, claim);

                var made = await custody
                    .CreateInInventoryAsync(
                        claimCtx,
                        buyer,
                        [new FurniToMake(row.FurnitureDefinitionEntityId, row.ExtraData)],
                        cause.StartingAt(cause.FirstSeq + 3),
                        ct
                    )
                    .ConfigureAwait(false);

                claimCtx.HandOverPaid(cause);

                return UnitOfWork.Commit<CustodyFurni?>(made[0]);
            },
            ct
        );
    }

    public async Task<ImmutableArray<MarketplacePrivateOfferSnapshot>> GetPrivateOffersAsync(
        PlayerId player,
        MarketplacePrivateOfferDirectionType direction,
        CancellationToken ct
    )
    {
        var now = Now();
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var offers = dbCtx.MarketplaceOffers.AsNoTracking();

        // What is made to the player is listed while it can be bought; what they made, open or
        // sold, so they see what became of it.
        offers =
            direction == MarketplacePrivateOfferDirectionType.Received
                ? offers.Where(x =>
                    x.RecipientPlayerEntityId == player.Value
                    && x.State == MarketplaceOfferEntity.STATE_OPEN
                )
                : offers.Where(x =>
                    x.PlayerEntityId == player.Value && x.RecipientPlayerEntityId != null
                );

        var rows = await offers
            .OrderByDescending(x => x.Id)
            .Take(Math.Max(0, _config.OfferListLimit))
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var averages = await AveragePricesAsync(dbCtx, now, ct).ConfigureAwait(false);

        return
        [
            .. rows.Select(row =>
                    Describe(row, now) is { } offer
                        ? new MarketplacePrivateOfferSnapshot
                        {
                            RecipientId = row.RecipientPlayerEntityId!.Value,
                            SellerId = row.PlayerEntityId,
                            Offer = offer with
                            {
                                AveragePrice = averages.GetValueOrDefault(
                                    row.FurnitureDefinitionEntityId
                                ),
                            },
                        }
                        : null
                )
                .OfType<MarketplacePrivateOfferSnapshot>(),
        ];
    }

    public Task<ImmutableArray<int>> CancelAllOffersAsync(PlayerId player, CancellationToken ct) =>
        RecallAllAsync(player, privateOffers: false, ct);

    public Task<ImmutableArray<int>> CancelAllPrivateOffersAsync(
        PlayerId player,
        CancellationToken ct
    ) => RecallAllAsync(player, privateOffers: true, ct);

    /// <summary>
    /// Takes back every unsold own offer, the public ones (open or expired) or the private ones
    /// (which never expire), each as <see cref="CancelOfferAsync"/> takes one back. An offer
    /// bought in between is not taken back and not named.
    /// </summary>
    private async Task<ImmutableArray<int>> RecallAllAsync(
        PlayerId player,
        bool privateOffers,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var unsold = dbCtx
            .MarketplaceOffers.AsNoTracking()
            .Where(x =>
                x.PlayerEntityId == player.Value && x.State == MarketplaceOfferEntity.STATE_OPEN
            );

        unsold = privateOffers
            ? unsold.Where(x => x.RecipientPlayerEntityId != null)
            : unsold.Where(x => x.RecipientPlayerEntityId == null);

        var offerIds = await unsold.Select(x => x.Id).ToListAsync(ct).ConfigureAwait(false);

        var taken = ImmutableArray.CreateBuilder<int>(offerIds.Count);

        foreach (var offerId in offerIds)
            if (await CancelOfferAsync(player, offerId, ct).ConfigureAwait(false))
                taken.Add(offerId);

        return taken.ToImmutable();
    }

    public async Task<bool> ClearOwnHistoryAsync(
        PlayerId player,
        int category,
        CancellationToken ct
    )
    {
        var now = Now();
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        switch (category)
        {
            case (int)MarketplaceOfferStatus.Sold:
                // The rows stay for the price history and the credits still to be paid.
                await dbCtx
                    .MarketplaceOffers.Where(x =>
                        x.PlayerEntityId == player.Value
                        && x.State == MarketplaceOfferEntity.STATE_SOLD
                        && x.RecipientPlayerEntityId == null
                    )
                    .ExecuteUpdateAsync(
                        u => u.SetProperty(x => x.HistoryCleared, true),
                        CancellationToken.None
                    )
                    .ConfigureAwait(false);

                return true;
            case (int)MarketplaceOfferStatus.Expired:
                // Inference: an expired offer still holds its item, so clearing one takes the
                // item back rather than losing it.
                var expired = await dbCtx
                    .MarketplaceOffers.AsNoTracking()
                    .Where(x =>
                        x.PlayerEntityId == player.Value
                        && x.State == MarketplaceOfferEntity.STATE_OPEN
                        && x.RecipientPlayerEntityId == null
                        && x.ExpiresAt <= now
                    )
                    .Select(x => x.Id)
                    .ToListAsync(ct)
                    .ConfigureAwait(false);

                foreach (var offerId in expired)
                    await CancelOfferAsync(player, offerId, ct).ConfigureAwait(false);

                return true;
            default:
                return false;
        }
    }

    public async Task<ImmutableArray<int>> GetUnredeemedRevenueAsync(
        PlayerId player,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var revenue = await dbCtx
            .MarketplaceOffers.AsNoTracking()
            .Where(x =>
                x.PlayerEntityId == player.Value
                && x.State == MarketplaceOfferEntity.STATE_SOLD
                && !x.CreditsRedeemed
            )
            .OrderBy(x => x.SoldAt)
            .ThenBy(x => x.Id)
            .Select(x => x.Revenue)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return [.. revenue];
    }

    public async Task<int> RedeemCreditsAsync(PlayerId player, CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var sold = await dbCtx
            .MarketplaceOffers.AsNoTracking()
            .Where(x =>
                x.PlayerEntityId == player.Value
                && x.State == MarketplaceOfferEntity.STATE_SOLD
                && !x.CreditsRedeemed
            )
            .Select(x => new { x.Id, x.Revenue })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var wallet = grainFactory.GetPlayerWalletGrain(player);
        var total = 0;

        // Sale by sale, each paid before it is marked, under a credit referenced by its offer: a
        // credit that fails leaves the sale waiting for the next redeem, and a redeem that stops
        // between the two (or runs at the same moment as another) pays nothing twice.
        // The revenue leaves its offer (seq 0) with the mark, the wallet's credit is seq 1.
        foreach (var offer in sold)
        {
            var cause = MovementCause.New(MovementCauses.MARKET_REDEEM, player.Value, offer.Id);

            if (offer.Revenue > 0)
            {
                var credited = await wallet
                    .CreditAsync(
                        CurrencyKind.Credits,
                        offer.Revenue,
                        RedeemReference(offer.Id),
                        cause.StartingAt(1),
                        CancellationToken.None
                    )
                    .ConfigureAwait(false);

                if (credited == WalletCreditResult.Rejected)
                {
                    logger.LogWarning(
                        "Marketplace offer {OfferId}: the wallet of player {PlayerId} refused {Revenue} credits; left to redeem",
                        offer.Id,
                        player.Value,
                        offer.Revenue
                    );

                    continue;
                }
            }

            var marked = await dbCtxFactory
                .InTransactionAsync(
                    async markCtx =>
                    {
                        var count = await markCtx
                            .MarketplaceOffers.Where(x => x.Id == offer.Id && !x.CreditsRedeemed)
                            .ExecuteUpdateAsync(
                                u => u.SetProperty(x => x.CreditsRedeemed, true),
                                CancellationToken.None
                            )
                            .ConfigureAwait(false);

                        if (count == 0)
                            return UnitOfWork.Rollback(false);

                        if (offer.Revenue > 0)
                            movements.Record(
                                markCtx,
                                AssetMovement.For(
                                    cause,
                                    0,
                                    Now(),
                                    REVENUE,
                                    OfferPlace(player.Value, offer.Id),
                                    AssetPlace.Nowhere,
                                    offer.Revenue
                                )
                            );

                        return UnitOfWork.Commit(true);
                    },
                    CancellationToken.None
                )
                .ConfigureAwait(false);

            if (marked)
                total += offer.Revenue;
        }

        return total;
    }

    private static string RedeemReference(int offerId) =>
        REDEEM_REFERENCE_PREFIX + offerId.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// What the seller receives for a sale at <paramref name="price"/>: Flash's
    /// <c>MarketplaceView.calculateFinalPrice</c> (inventory/marketplace/MarketplaceView.as:325),
    /// the price less a fee of the selling percentage plus half the price's share of the half tax limit
    /// (Flash's Math.round rounds halves up).
    /// </summary>
    public int Revenue(int price)
    {
        var halfTax = _config.HalfTaxLimit > 0 ? 0.5 * price / _config.HalfTaxLimit : 0;
        var fee = (int)
            Math.Ceiling(
                Math.Round(
                    1000 * (price * (_config.SellingFeePercentage / 100.0 + halfTax)),
                    MidpointRounding.AwayFromZero
                ) / 1000
            );

        return Math.Max(0, price - fee);
    }

    private bool TokensUsed => _config.TokenBatchSize > 0;

    private DateTime Now() => time.GetUtcNow().UtcDateTime;

    private static DateTime Today(DateTime now) => now.Date;

    /// <summary>
    /// The open public offers: what the search, the item stats and the next cheapest offer read.
    /// A private offer is its recipient's alone.
    /// </summary>
    private static IQueryable<MarketplaceOfferEntity> OpenOffers(
        TurboDbContext dbCtx,
        DateTime now
    ) =>
        dbCtx.MarketplaceOffers.Where(x =>
            x.State == MarketplaceOfferEntity.STATE_OPEN
            && x.RecipientPlayerEntityId == null
            && x.ExpiresAt > now
        );

    /// <summary>Whether an offer is of the search's "Type" (client build 116's offer source).</summary>
    private static bool IsOfSource(
        MarketplaceOfferSnapshot offer,
        MarketplaceOfferSourceType source
    ) =>
        source switch
        {
            MarketplaceOfferSourceType.Collectibles => offer.FurniType
                == MarketplaceFurniType.Unique,
            MarketplaceOfferSourceType.Furni => offer.FurniType != MarketplaceFurniType.Unique,
            _ => true,
        };

    /// <summary>
    /// Selling gives items away, so the hotel's trade policy decides it as it decides trades: a
    /// locked account has no trading privilege, and one that only receives in trades, or lacks
    /// the trading pass, cannot sell.
    /// </summary>
    private Task<TradeStandingType> TradeStandingAsync(PlayerId player, CancellationToken ct) =>
        tradePolicy.GetTradeStandingAsync(player, ct);

    private async Task<int> TokensAsync(PlayerId player, CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return await dbCtx
            .MarketplaceTokens.Where(x => x.PlayerEntityId == player.Value)
            .Select(x => x.Tokens)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The average public sale price per definition over the configured period. A private sale is
    /// at whatever price two friends agree on, so it moves no price.
    /// </summary>
    private async Task<Dictionary<int, int>> AveragePricesAsync(
        TurboDbContext dbCtx,
        DateTime now,
        CancellationToken ct
    )
    {
        var since = now.AddDays(-_config.AveragePricePeriod);
        var averages = await dbCtx
            .MarketplaceOffers.AsNoTracking()
            .Where(x =>
                x.State == MarketplaceOfferEntity.STATE_SOLD
                && x.RecipientPlayerEntityId == null
                && x.SoldAt >= since
            )
            .GroupBy(x => x.FurnitureDefinitionEntityId)
            .Select(x => new { Id = x.Key, Average = x.Average(y => (double)y.Price) })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return averages.ToDictionary(x => x.Id, x => (int)Math.Round(x.Average));
    }

    /// <summary>Sales per definition since midnight (UTC): what sorts 3 and 4 ("traded today") order by.</summary>
    private static async Task<Dictionary<int, int>> SoldTodayAsync(
        TurboDbContext dbCtx,
        DateTime now,
        CancellationToken ct
    )
    {
        var today = Today(now);
        var counts = await dbCtx
            .MarketplaceOffers.AsNoTracking()
            .Where(x =>
                x.State == MarketplaceOfferEntity.STATE_SOLD
                && x.RecipientPlayerEntityId == null
                && x.SoldAt >= today
            )
            .GroupBy(x => x.FurnitureDefinitionEntityId)
            .Select(x => new { Id = x.Key, Count = x.Count() })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return counts.ToDictionary(x => x.Id, x => x.Count);
    }

    /// <summary>
    /// After a lost purchase: the cheapest other open offer of the same kind at its price
    /// (<c>catalog.marketplace.confirm_higher_*</c>), or sold out when there is none.
    /// </summary>
    private async Task<MarketplaceBuyResult> NextOfferAsync(
        TurboDbContext dbCtx,
        MarketplaceOfferEntity lost,
        DateTime now,
        CancellationToken ct
    )
    {
        var lostOffer = Describe(lost, now);
        var candidates = await OpenOffers(dbCtx, now)
            .AsNoTracking()
            .Where(x =>
                x.FurnitureDefinitionEntityId == lost.FurnitureDefinitionEntityId && x.Id != lost.Id
            )
            .OrderBy(x => x.Price)
            .ThenBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var next = candidates.FirstOrDefault(x =>
            lostOffer is null || Describe(x, now)?.ExtraData == lostOffer.ExtraData
        );

        return next is null
            ? new MarketplaceBuyResult(MarketplaceBuyResultCode.SoldOut, 0, 0, lost.Id)
            : new MarketplaceBuyResult(
                MarketplaceBuyResultCode.PriceChanged,
                next.Id,
                next.Price,
                lost.Id
            );
    }

    /// <summary>
    /// The movements of a listing after its items left the inventory: each item, made again as
    /// its offer, under the offer's id, so the item a sale or take-back later gives links to it.
    /// </summary>
    private static List<AssetMovement> Listed(
        MovementCause cause,
        IReadOnlyList<FurnitureItemSnapshot> taken,
        IReadOnlyList<MarketplaceOfferEntity> rows,
        DateTime now
    ) =>
        [
            .. rows.Select(
                (row, i) =>
                    AssetMovement.For(
                        cause with
                        {
                            CauseRef = row.Id.ToString(CultureInfo.InvariantCulture),
                        },
                        checked((short)(cause.FirstSeq + i)),
                        now,
                        new AssetRef(
                            AssetKind.Furni,
                            taken[i].ItemId.Value,
                            row.FurnitureDefinitionEntityId,
                            null
                        ),
                        AssetPlace.Nowhere,
                        OfferPlace(row.PlayerEntityId, row.Id),
                        snapshot: new AssetSnapshot(row.FurnitureDefinitionEntityId, row.ExtraData)
                    )
            ),
        ];

    /// <summary>
    /// The movements of an offer's claim, from <paramref name="cause"/>'s first seq: its item off
    /// the offer (its listing made it there; an offer listed before the item's id was kept has
    /// none), then, on a sale, the <paramref name="price"/> onto the offer and the marketplace's fee
    /// off it again (<see cref="MovementCauses.MARKET_FEE"/>), so the offer holds the seller's
    /// <paramref name="revenue"/> until redeemed and the fee is a movement of its own.
    /// </summary>
    private static List<AssetMovement> Claimed(
        MovementCause cause,
        MarketplaceOfferEntity row,
        int price,
        int revenue,
        DateTime now
    )
    {
        var claimed = new List<AssetMovement>(3);
        var offer = OfferPlace(row.PlayerEntityId, row.Id);

        if (row.ListedFurnitureId is { } itemId)
            claimed.Add(
                AssetMovement.For(
                    cause,
                    cause.FirstSeq,
                    now,
                    new AssetRef(AssetKind.Furni, itemId, row.FurnitureDefinitionEntityId, null),
                    offer,
                    AssetPlace.Nowhere,
                    snapshot: new AssetSnapshot(row.FurnitureDefinitionEntityId, row.ExtraData)
                )
            );

        if (price > 0)
            claimed.Add(
                AssetMovement.For(
                    cause,
                    checked((short)(cause.FirstSeq + 1)),
                    now,
                    REVENUE,
                    AssetPlace.Nowhere,
                    offer,
                    price
                )
            );

        if (price - revenue > 0)
            claimed.Add(
                AssetMovement.For(
                    cause with
                    {
                        Cause = MovementCauses.MARKET_FEE,
                    },
                    checked((short)(cause.FirstSeq + 2)),
                    now,
                    REVENUE,
                    offer,
                    AssetPlace.Nowhere,
                    price - revenue
                )
            );

        return claimed;
    }

    private static AssetPlace OfferPlace(int sellerId, int offerId) =>
        new(sellerId, PlaceKind.MarketplaceOffer, offerId, null);

    private async Task GiveItemAsync(
        PlayerId player,
        MarketplaceOfferEntity row,
        MovementCause cause
    )
    {
        var given = await grainFactory
            .GetInventoryGrain(player)
            .GrantFurnitureAsync(
                row.FurnitureDefinitionEntityId,
                row.ExtraData,
                cause,
                CancellationToken.None
            )
            .ConfigureAwait(false);

        if (given is null)
            logger.LogError(
                "Marketplace offer {OfferId}: definition {DefinitionId} is missing, player {PlayerId} got nothing",
                row.Id,
                row.FurnitureDefinitionEntityId,
                player.Value
            );
    }

    /// <summary>A row as the client draws it, or null when its definition is gone.</summary>
    private MarketplaceOfferSnapshot? Describe(MarketplaceOfferEntity row, DateTime now)
    {
        var definition = definitions.TryGetDefinition(row.FurnitureDefinitionEntityId);

        if (definition is null)
            return null;

        var stuff = furnitureLoader
            .Create(row.Id, row.PlayerEntityId, string.Empty, definition, row.ExtraData, null)
            .GetSnapshot()
            .StuffData;
        var isWall = definition.ProductType == ProductType.Wall;
        // A private offer stays open until it is bought or taken back.
        var isPrivate = row.RecipientPlayerEntityId is not null;
        var expired =
            row.State == MarketplaceOfferEntity.STATE_OPEN && !isPrivate && row.ExpiresAt <= now;

        return new MarketplaceOfferSnapshot
        {
            OfferId = row.Id,
            FurniTypeId = definition.SpriteId,
            FurniType =
                isWall ? MarketplaceFurniType.Wall
                : stuff?.UniqueNumber > 0 ? MarketplaceFurniType.Unique
                : MarketplaceFurniType.Floor,
            ExtraData = isWall
                ? (stuff as LegacyStuffSnapshot)?.Data ?? string.Empty
                : string.Empty,
            StuffData = isWall ? null : stuff,
            Price = row.Price,
            Status =
                row.State == MarketplaceOfferEntity.STATE_SOLD ? MarketplaceOfferStatus.Sold
                : expired ? MarketplaceOfferStatus.Expired
                : MarketplaceOfferStatus.Open,
            TimeLeftMinutes =
                isPrivate || expired || row.State != MarketplaceOfferEntity.STATE_OPEN
                    ? 0
                    : (int)Math.Ceiling((row.ExpiresAt - now).TotalMinutes),
            AveragePrice = 0,
            StatusTime =
                row.State == MarketplaceOfferEntity.STATE_SOLD
                    ? new DateTimeOffset(
                        DateTime.SpecifyKind(row.SoldAt ?? now, DateTimeKind.Utc)
                    ).ToUnixTimeMilliseconds()
                    : new DateTimeOffset(
                        DateTime.SpecifyKind(row.ExpiresAt, DateTimeKind.Utc)
                    ).ToUnixTimeMilliseconds(),
        };
    }

    /// <summary>
    /// What one public row stands for: a definition, a wall item's data (each poster its own row),
    /// and a limited edition's own offer unless the search combines them.
    /// </summary>
    private static string GroupKey(
        MarketplaceOfferEntity row,
        MarketplaceOfferSnapshot offer,
        bool combineUniques
    ) =>
        offer.FurniType switch
        {
            MarketplaceFurniType.Wall => $"{row.FurnitureDefinitionEntityId}:w:{offer.ExtraData}",
            MarketplaceFurniType.Unique when !combineUniques =>
                $"{row.FurnitureDefinitionEntityId}:u:{row.Id}",
            MarketplaceFurniType.Unique => $"{row.FurnitureDefinitionEntityId}:u",
            _ => $"{row.FurnitureDefinitionEntityId}",
        };

    /// <summary>How a purchase ended: bought, the buyer could not pay, or someone else claimed it first (the buyer refunded).</summary>
    private enum Purchase
    {
        Bought,
        CouldNotPay,
        Lost,
    }

    private static string EscapeLike(string text) =>
        text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
