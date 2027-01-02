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
using Turbo.Catalog.Exceptions;
using Turbo.Database.Context;
using Turbo.Database.Extensions;
using Turbo.Events;
using Turbo.Players.Configuration;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Events;
using Turbo.Primitives.Catalog.Grains;
using Turbo.Primitives.Catalog.Providers;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Hotel;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Pets;
using Turbo.Primitives.Pets.Providers;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Policies;
using Turbo.Primitives.Quests;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots;

namespace Turbo.Catalog.Grains;

/// <summary>
/// One player's catalog purchases, keyed by the player id so they run one at a time. It holds
/// no state of its own: the wallet and the inventory it calls own what changes.
/// </summary>
internal sealed partial class CatalogPurchaseGrain : Grain, ICatalogPurchaseGrain
{
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory;
    private readonly CatalogConfig _catalogConfig;
    private readonly IGrainFactory _grainFactory;
    private readonly IWordFilter _wordFilter;
    private readonly ICatalogService _catalogService;
    private readonly IPetBreedProvider _petBreedProvider;
    private readonly IFurnitureDefinitionProvider _definitionProvider;
    private readonly IGiftWrappingProvider _giftWrappingProvider;
    private readonly ICommunityGoalService _communityGoals;
    private readonly IBonusRareService _bonusRare;
    private readonly IGamePolicies _policies;
    private readonly IPlayerSafetyLockService _safetyLock;
    private readonly EventSystem _events;
    private readonly ILogger<ICatalogPurchaseGrain> _logger;

    /// <summary>Days of used-up membership that earn a club gift; never zero, so it can divide.</summary>
    private readonly int _giftIntervalDays;

    public CatalogPurchaseGrain(
        IDbContextFactory<TurboDbContext> dbCtxFactory,
        IOptions<PlayerConfig> playerConfig,
        IOptions<CatalogConfig> catalogConfig,
        IGrainFactory grainFactory,
        IWordFilter wordFilter,
        ICatalogService catalogService,
        IPetBreedProvider petBreedProvider,
        IFurnitureDefinitionProvider definitionProvider,
        IGiftWrappingProvider giftWrappingProvider,
        ICommunityGoalService communityGoals,
        IBonusRareService bonusRare,
        IGamePolicies policies,
        IPlayerSafetyLockService safetyLock,
        EventSystem events,
        ILogger<ICatalogPurchaseGrain> logger
    )
    {
        _dbCtxFactory = dbCtxFactory;
        _giftIntervalDays = Math.Max(1, playerConfig.Value.Subscriptions.ClubGiftIntervalDays);
        _catalogConfig = catalogConfig.Value;
        _grainFactory = grainFactory;
        _wordFilter = wordFilter;
        _catalogService = catalogService;
        _petBreedProvider = petBreedProvider;
        _definitionProvider = definitionProvider;
        _giftWrappingProvider = giftWrappingProvider;
        _communityGoals = communityGoals;
        _bonusRare = bonusRare;
        _policies = policies;
        _safetyLock = safetyLock;
        _events = events;
        _logger = logger;
    }

    /// <summary>
    /// A safety locked account buys nothing: the client greys its buy and gift buttons
    /// (<c>PurchaseCatalogWidget.enableBuyButton</c> / <c>enableGiftButton</c>), and a purchase that
    /// comes anyway gets purchase error 8 (<c>catalog.alert.purchaseerror.description.8</c>).
    /// </summary>
    private async Task ValidateNotSafetyLockedAsync(CancellationToken ct)
    {
        if (await _safetyLock.IsLockedAsync(this.GetPlayerId(), ct))
            throw new CatalogPurchaseException(CatalogPurchaseErrorType.SafetyLocked);
    }

    public async Task<CatalogPurchaseResult> PurchaseOfferFromCatalogAsync(
        CatalogType catalogType,
        int offerId,
        string extraParam,
        int quantity,
        CancellationToken ct
    )
    {
        quantity = Math.Max(1, quantity);

        await ValidateNotSafetyLockedAsync(ct);

        // An offer on a page the buyer may not see is one the catalog does not have for them.
        var snapshot = await _catalogService.GetCatalogSnapshotForPlayerAsync(
            catalogType,
            this.GetPlayerId(),
            ct
        );

        if (!snapshot.OffersById.TryGetValue(offerId, out var offer))
            throw new CatalogPurchaseException(CatalogPurchaseErrorType.OfferNotFound);

        // The client shows the quantity spinner only on an offer that can be bundled, and stops it
        // at the bulk-buy ruleset's maximum (ProductViewCatalogWidget.setSpinnerToBundleRuleset).
        if (
            quantity > 1
            && (!offer.CanBundle || quantity > _catalogConfig.BundleDiscount.MaxPurchaseSize)
        )
        {
            _logger.LogWarning(
                "Player {PlayerId} tried to buy {Quantity} of offer {OfferId}",
                this.GetPlayerId(),
                quantity,
                offerId
            );

            throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
        }

        // Hidden in the catalog editor: not shown, so not sold either, even to a client that
        // still knows its id. Its page being hidden is not the same: the club window sells the
        // memberships, and a hotel keeps them on a page of their own out of the navigator.
        if (!offer.Visible)
            throw new CatalogPurchaseException(CatalogPurchaseErrorType.OfferNotFound);

        // A club gift sits in the normal catalog like any other offer and is priced at nothing,
        // because it is earned rather than sold. Buying one is not a purchase this shop makes:
        // it goes through ClaimClubGiftAsync, which spends a gift the member has earned.
        if (offer.ClubGiftDaysRequired is not null)
        {
            _logger.LogWarning(
                "Player {PlayerId} tried to buy club gift offer {OfferId} instead of claiming it",
                this.GetPlayerId(),
                offerId
            );

            throw new CatalogPurchaseException(CatalogPurchaseErrorType.OfferNotFound);
        }

        // A limited series is sold by its raffle alone (CatalogLtdRaffleGrain), which numbers
        // each copy and counts what is left. Bought here it would be an unnumbered copy, and as
        // many of them as the buyer could pay for. The handler of a normal purchase sends the
        // buyer to the raffle, but it is not the only packet that names an offer.
        if (offer.Products.Any(x => x.UniqueSize > 0))
        {
            _logger.LogWarning(
                "Player {PlayerId} tried to buy limited offer {OfferId} past its raffle",
                this.GetPlayerId(),
                offerId
            );

            throw new CatalogPurchaseException(CatalogPurchaseErrorType.OfferNotFound);
        }

        await ValidateClubLevelAsync(offer, ct);

        // Paid for is the quantity; given is that and the free items the bulk-buy ruleset earns
        // it, which the client showed as the spinner's bonus line and in the confirmation. The
        // builders club has no bonus line (bundleDiscountEnabled), so no free items either.
        var units =
            catalogType == CatalogType.Normal && offer.CanBundle
                ? quantity + _catalogConfig.BundleDiscount.FreeItems(quantity)
                : quantity;

        // The hotel's plugins may refuse it, or change what it costs or gives (IPurchasePolicy).
        var request = new PurchaseRequest(
            this.GetPlayerId(),
            offer.Products.Any(x => x.SubscriptionType is not null)
                ? PurchaseKind.ClubMembership
                : PurchaseKind.Catalog,
            catalogType,
            offer,
            quantity,
            ExtraParam: extraParam
        );
        var decision = await DecideAsync(request, Priced(offer, quantity, units), ct);

        units = decision.Units;

        // Or hand it over themselves (IPurchaseFulfilment): paid for here, given by the plugin.
        if (_policies.FulfilmentFor(request) is { } fulfilment)
        {
            await FulfilByPluginAsync(
                fulfilment,
                request,
                offer,
                decision,
                MovementCause.New(
                    MovementCauses.CATALOG_PURCHASE,
                    this.GetPlayerId().Value,
                    offerId
                ),
                ct
            );

            CountForRewardTracks();

            if (catalogType == CatalogType.Normal)
                await RecordReceptionProgressAsync(
                    offer,
                    ToDebitRequests(decision, offer),
                    quantity,
                    ct
                );

            _events.PublishCommitted(Completed(request, decision, units, []));

            return new CatalogPurchaseResult { Offer = offer };
        }

        ValidatePetProducts(offer, extraParam);
        extraParam = PrepareTrophyInscription(offer, extraParam);
        await ValidateSubscriptionProductsAsync(offer, units, ct);
        await ValidateEffectProductsAsync(offer, units, ct);
        await ValidateBadgeProductsAsync(offer, ct);

        await ValidateGuildProductsAsync(offer, extraParam, ct);
        ValidateProductStuffData(offer);
        await ValidateBadgeDisplayProductsAsync(offer, extraParam, ct);

        var debitRequests = ToDebitRequests(decision, offer);
        var cause = MovementCause.New(
            MovementCauses.CATALOG_PURCHASE,
            this.GetPlayerId().Value,
            offerId
        );

        var parts = OfferDelivery.PartsOf(offer, units);
        var granted = await BuyAsync(
            debitRequests,
            parts,
            cause,
            goodsCause =>
                _grainFactory.HandOverOfferAsync(
                    this.GetPlayerId(),
                    offer,
                    parts,
                    extraParam,
                    units,
                    goodsCause,
                    _logger,
                    ct
                ),
            ct
        ) ?? [];

        await OpenGuildForumAsync(offer, extraParam, ct);

        CountForRewardTracks();

        if (catalogType == CatalogType.Normal)
            await RecordReceptionProgressAsync(offer, debitRequests, quantity, ct);

        _events.PublishCommitted(
            Completed(request, decision, units, [.. granted.Select(x => x.ItemId)])
        );

        // The confirmation lists the furni bought after the offer, floor and wall apart.
        return new CatalogPurchaseResult
        {
            Offer = offer,
            FloorItemIds =
            [
                .. granted
                    .Where(x => x.Definition.ProductType != ProductType.Wall)
                    .Select(x => x.ItemId),
            ],
            WallItemIds =
            [
                .. granted
                    .Where(x => x.Definition.ProductType == ProductType.Wall)
                    .Select(x => x.ItemId),
            ],
        };
    }

    /// <summary>
    /// A reward track task of that type counts the purchase (the player's grain ignores it when no
    /// task does); the purchase does not wait on it.
    /// </summary>
    private void CountForRewardTracks() =>
        _grainFactory
            .GetPlayerRewardTrackGrain(this.GetPlayerId())
            .RecordActionAsync(
                RewardTrackActionTypes.BUY_FROM_CATALOGUE,
                "",
                CancellationToken.None
            )
            .LogAndForget(
                _logger,
                "count a catalogue purchase of player {PlayerId}",
                this.GetPlayerId()
            );

    /// <summary>
    /// What a purchase counts for on the reception: the items, for the running community goal when
    /// bought from its pages, and the credits spent, for the bonus rare. The purchase is made
    /// whatever happens here: what couldn't be counted is logged, not refunded.
    /// </summary>
    private async Task RecordReceptionProgressAsync(
        CatalogOfferSnapshot offer,
        List<WalletDebitRequest> debitRequests,
        int quantity,
        CancellationToken ct
    )
    {
        try
        {
            await _communityGoals.ContributeAsync(this.GetPlayerId(), offer.PageId, quantity, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(
                ex,
                "Player {PlayerId}'s purchase of offer {OfferId} did not count for the community goal",
                this.GetPlayerId(),
                offer.Id
            );
        }

        var credits = debitRequests
            .Where(x => x.CurrencyKind.CurrencyType == CurrencyType.Credits)
            .Sum(x => x.Amount);

        try
        {
            await _bonusRare.RecordCatalogSpendingAsync(this.GetPlayerId(), credits, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(
                ex,
                "Player {PlayerId}'s purchase of offer {OfferId} did not count for the bonus rare",
                this.GetPlayerId(),
                offer.Id
            );
        }
    }

    /// <summary>
    /// An effect product has to name an effect the player can still be given copies of. Refused
    /// before any money moves, since the grant runs after the debit: an effect they already have
    /// for good, or copies past the cap, would otherwise be charged for and refunded. Copies of
    /// one effect across the offer's products are added up, as the grant will add them.
    /// </summary>
    private async Task ValidateEffectProductsAsync(
        CatalogOfferSnapshot offer,
        int quantity,
        CancellationToken ct
    )
    {
        var copiesByEffect = EffectProducts.CountCopies(offer.Products, quantity);

        if (copiesByEffect is null)
        {
            _logger.LogError("An effect product of offer {OfferId} names no effect", offer.Id);

            throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
        }

        if (copiesByEffect.Count == 0)
            return;

        // One call for the whole offer: its effects are judged together, so a purchase that would
        // give the first and then fail on the second is refused now and not after the first is given.
        var result = await _grainFactory
            .GetPlayerEffectGrain(this.GetPlayerId())
            .CheckGiveEffectsAsync(
                [
                    .. copiesByEffect.Select(x => new EffectGrantRequest
                    {
                        EffectId = x.Key,
                        Copies = (int)Math.Min(x.Value, int.MaxValue),
                    }),
                ],
                ct
            );

        if (result != EffectGrantResult.Granted)
            throw new CatalogPurchaseException(EffectProducts.ErrorFor(result));
    }

    /// <summary>
    /// A badge product gives its badge, which a player has or has not: one they have already
    /// is refused before any money moves, with the client's own "badge owned" error.
    /// </summary>
    private async Task ValidateBadgeProductsAsync(CatalogOfferSnapshot offer, CancellationToken ct)
    {
        var badges = _grainFactory.GetPlayerBadgeGrain(this.GetPlayerId());
        var owned = await Task.WhenAll(
            OfferDelivery.BadgePartsOf(offer).Select(x => badges.HasBadgeAsync(x.Code, ct))
        );

        if (owned.Any(x => x))
            throw new CatalogPurchaseException(CatalogPurchaseErrorType.BadgeOwned);
    }

    /// <summary>
    /// A product that sells membership has to say how much of it. Refuse the offer before any
    /// money moves, rather than charging for days that were never configured. A furni limit upgrade
    /// is for a Builders Club member, whom alone the client lets buy it
    /// (<c>BuilderAddonsCatalogWidget</c>), and has to fit under the hotel's ceiling.
    /// </summary>
    private async Task ValidateSubscriptionProductsAsync(
        CatalogOfferSnapshot offer,
        int quantity,
        CancellationToken ct
    )
    {
        foreach (var product in offer.Products)
        {
            if (product.SubscriptionType is not { } subscriptionType)
                continue;

            if (GivesMembership(product))
                continue;

            _logger.LogError(
                "Product {ProductId} of offer {OfferId} grants {SubscriptionType} but no days",
                product.Id,
                offer.Id,
                subscriptionType
            );

            throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
        }

        var furni = OfferDelivery.FurniLimitIncreaseOf(offer, quantity);

        if (furni == 0)
            return;

        var builders = await _grainFactory
            .GetPlayerSubscriptionGrain(this.GetPlayerId())
            .GetAsync(SubscriptionType.BuildersClub, ct);

        if (builders.IsActive && builders.FurniLimit + furni <= builders.MaxFurniLimit)
            return;

        _logger.LogWarning(
            "Player {PlayerId} may not buy furni limit upgrade offer {OfferId} ({Furni} furni): member {IsMember}, limit {FurniLimit} of {MaxFurniLimit}",
            this.GetPlayerId(),
            offer.Id,
            furni,
            builders.IsActive,
            builders.FurniLimit,
            builders.MaxFurniLimit
        );

        throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
    }

    /// <summary>
    /// Whether a membership product gives anything: days, or furni on top of the Builders Club limit.
    /// </summary>
    private static bool GivesMembership(CatalogProductSnapshot product) =>
        product.SubscriptionDays > 0
        || product is { SubscriptionType: SubscriptionType.BuildersClub, FurniLimitIncrease: > 0 };

    /// <summary>
    /// Guild furni is bought for a group, and the group travels in the purchase's extra param.
    /// The catalog page only offers groups the buyer is in, so this is the check against a
    /// client that sent one it was never shown — without it, anyone could wear any group's badge
    /// on their furni.
    /// </summary>
    private async Task ValidateGuildProductsAsync(
        CatalogOfferSnapshot offer,
        string extraParam,
        CancellationToken ct
    )
    {
        var isGuildOffer = offer.Products.Any(product =>
            GuildFurnitureLogicNames.IsGuildFurniture(
                _definitionProvider.TryGetDefinition(product.FurniDefinitionId)?.LogicName
            )
        );

        if (!isGuildOffer)
            return;

        if (
            !int.TryParse(
                extraParam,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var guildId
            )
            || guildId <= 0
        )
            throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);

        var rank = await _grainFactory
            .GetGuildGrain(GuildId.Parse(guildId))
            .GetMemberRankAsync(this.GetPlayerId(), ct);

        if (GuildMemberRanks.IsMember(rank))
            return;

        // Staff may buy for any group, as the client's group selector offers them at security
        // level 4; the group still has to exist.
        if (
            !await _grainFactory.HasPermissionAsync(
                this.GetPlayerId(),
                PermissionNodes.Catalog.GUILD_ANY_GROUP,
                ct
            )
            || await _grainFactory
                .GetGuildDirectoryGrain()
                .GetSummaryAsync(GuildId.Parse(guildId), ct)
                is null
        )
            throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
    }

    /// <summary>
    /// A forum terminal opens its group's forum when the group's owner buys it ("In order to start
    /// a group forum the group owner must first purchase a forum terminal for the group"); a group
    /// that has one just gets another terminal (catalog.alert.group_has_forum). The purchase is
    /// made either way, so a failure here is logged rather than refunded.
    /// </summary>
    private async Task OpenGuildForumAsync(
        CatalogOfferSnapshot offer,
        string extraParam,
        CancellationToken ct
    )
    {
        if (
            !offer.Products.Any(product =>
                _definitionProvider.TryGetDefinition(product.FurniDefinitionId)?.LogicName
                == GuildFurnitureLogicNames.FORUM
            )
            || !int.TryParse(
                extraParam,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var guildId
            )
        )
            return;

        try
        {
            await _grainFactory
                .GetGuildForumGrain(GuildId.Parse(guildId))
                .OpenAsync(this.GetPlayerId(), ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to open the forum of group {GuildId} for player {PlayerId}",
                guildId,
                this.GetPlayerId()
            );
        }
    }

    /// <summary>
    /// A paper, poster or song disc is what its product's extra parameter names, and one that
    /// names nothing (or a song disc no song) would be sold as an item that shows nothing. That
    /// is the offer's fault, not the buyer's: logged, and refused before any money moves.
    /// </summary>
    private void ValidateProductStuffData(CatalogOfferSnapshot offer)
    {
        foreach (var product in offer.Products)
        {
            var category = _definitionProvider
                .TryGetDefinition(product.FurniDefinitionId)
                ?.FurniCategory;

            if (
                category is not { } named
                || !ProductStuffData.IsNamedByProduct(named)
                || ProductStuffData.IsValid(named, product.ExtraParam)
            )
                continue;

            _logger.LogError(
                "Product {ProductId} of offer {OfferId} sells {Category} furni but its extra param {ExtraParam} names none",
                product.Id,
                offer.Id,
                named,
                product.ExtraParam
            );

            throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
        }
    }

    /// <summary>
    /// A badge display shows the badge chosen on its catalog page, which travels in the extra
    /// param. Only a badge the buyer owns can be shown; anything else is refused before any
    /// money moves.
    /// </summary>
    private async Task ValidateBadgeDisplayProductsAsync(
        CatalogOfferSnapshot offer,
        string extraParam,
        CancellationToken ct
    )
    {
        var isBadgeDisplayOffer = offer.Products.Any(product =>
            BadgeDisplayData.IsBadgeDisplay(
                _definitionProvider.TryGetDefinition(product.FurniDefinitionId)?.LogicName
            )
        );

        if (!isBadgeDisplayOffer)
            return;

        var badgeCode = extraParam.Trim();

        if (
            badgeCode.Length > 0
            && await _grainFactory
                .GetPlayerBadgeGrain(this.GetPlayerId())
                .HasBadgeAsync(badgeCode, ct)
        )
            return;

        _logger.LogWarning(
            "Player {PlayerId} tried to buy badge display offer {OfferId} with badge {BadgeCode} they do not own",
            this.GetPlayerId(),
            offer.Id,
            badgeCode
        );

        throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
    }

    /// <summary>
    /// A pet purchase carries the name, breed and colour the buyer chose; refuse it before any
    /// money moves when it cannot be granted, since the grant runs after the debit.
    /// </summary>
    private void ValidatePetProducts(CatalogOfferSnapshot offer, string extraParam)
    {
        foreach (var product in offer.Products)
        {
            if (product.ProductType != ProductType.Pet)
                continue;

            if (
                !PetProductCodes.TryGetTypeId(product.ClassName, out var typeId)
                && !int.TryParse(
                    product.ExtraParam,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out typeId
                )
            )
            {
                _logger.LogError(
                    "Pet product {ProductId} of offer {OfferId} names no pet type",
                    product.Id,
                    offer.Id
                );

                throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
            }

            if (!PetPurchaseData.TryParse(extraParam, out var purchase))
                throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);

            var palette = _petBreedProvider.TryGetPalette(typeId, purchase.PaletteId);

            if (palette is null || !palette.Sellable)
                throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
        }
    }

    /// <summary>
    /// A trophy is engraved with the text typed on the trophy page, which travels in the extra
    /// param: refused when too long to engrave, before any money moves, and otherwise filtered so
    /// the inventory engraves it as it comes. Any other offer's extra param is left as sent.
    /// </summary>
    private string PrepareTrophyInscription(CatalogOfferSnapshot offer, string extraParam)
    {
        var isTrophyOffer = offer.Products.Any(product =>
            TrophyData.IsTrophy(
                _definitionProvider.TryGetDefinition(product.FurniDefinitionId)?.LogicName
            )
        );

        if (!isTrophyOffer)
            return extraParam;

        var maxLength = _catalogConfig.TrophyInscriptionMaxLength;

        if (extraParam.Trim().Length > maxLength)
            throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);

        return _wordFilter.FilterAndTruncate(extraParam, maxLength);
    }

    public async Task<CatalogOfferSnapshot> PurchaseRoomAdAsync(
        int offerId,
        RoomId roomId,
        int categoryId,
        string name,
        string description,
        bool extended,
        TimeSpan duration,
        CancellationToken ct
    )
    {
        var playerId = this.GetPlayerId();
        var snapshot = await _catalogService.GetCatalogSnapshotForPlayerAsync(
            CatalogType.Normal,
            playerId,
            ct
        );

        if (!snapshot.OffersById.TryGetValue(offerId, out var offer))
            throw new CatalogPurchaseException(CatalogPurchaseErrorType.OfferNotFound);

        await ValidateClubLevelAsync(offer, ct);

        var roomGrain = _grainFactory.GetRoomGrain(roomId);
        var controllerLevel = await roomGrain.GetControllerLevelAsync(playerId, ct);

        if (controllerLevel < RoomControllerType.Owner)
            throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);

        // A new promotion needs a free room; an extension needs a running one.
        var request = new PurchaseRequest(
            playerId,
            PurchaseKind.RoomAd,
            CatalogType.Normal,
            offer,
            1,
            RoomAd: new RoomAdRequest(roomId, categoryId, name, description, extended, duration)
        );
        var cause = MovementCause.New(MovementCauses.CATALOG_ROOM_AD, playerId.Value, offerId);
        var fulfilment = _policies.FulfilmentFor(request);

        // The room event is the hotel's own ad; a plugin that runs its ads its own way
        // (IPurchaseFulfilment) does not need the room's.
        if (fulfilment is null)
        {
            var activeEvent = await roomGrain.GetActiveEventAsync(ct);

            if (extended ? activeEvent is null : activeEvent is not null)
                throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
        }

        // The hotel's plugins may refuse it or change its price, as for any offer (IPurchasePolicy);
        // an ad is one ad, so the units they decide are not read.
        var decision = await DecideAsync(request, Priced(offer, 1, 1), ct);

        if (fulfilment is not null)
        {
            await FulfilByPluginAsync(fulfilment, request, offer, decision, cause, ct);
            _events.PublishCommitted(
                Completed(request, decision, 1, []) with
                {
                    RoomAdExtended = extended,
                }
            );

            return offer;
        }

        var debitRequests = ToDebitRequests(decision, offer);

        // Habbo's room ad offer is "room_ad_plus_badge": the ad and a badge product (RADZZ in the
        // official catalogue page). Every ad bought carries it, so one already owned is no refusal.
        ImmutableArray<OwedPart> parts =
        [
            new OwedPart { Type = OwedPartType.Goods },
            .. OfferDelivery.BadgePartsOf(offer),
        ];
        var created = await BuyAsync(
            debitRequests,
            parts,
            cause,
            adCause =>
                _grainFactory.HandOverAsync(
                    playerId,
                    parts,
                    eventCause =>
                        roomGrain.CreateEventAsync(
                            playerId,
                            categoryId,
                            name,
                            description,
                            duration,
                            eventCause,
                            ct
                        ),
                    null,
                    adCause,
                    _logger,
                    ct
                ),
            ct
        );

        _events.PublishCommitted(
            Completed(request, decision, 1, []) with
            {
                RoomAd = created,
                RoomAdExtended = extended,
            }
        );

        return offer;
    }

    /// <summary>
    /// A club-only offer refused before any money moves. The client greys these out for a
    /// non-member, but the level travels to it in the offer and nothing stopped a client from
    /// sending the purchase anyway.
    /// </summary>
    private async Task ValidateClubLevelAsync(CatalogOfferSnapshot offer, CancellationToken ct)
    {
        if (offer.RequiresClub && !await _grainFactory.HasActiveClubAsync(this.GetPlayerId(), ct))
            throw new CatalogPurchaseException(CatalogPurchaseErrorType.RequiresHabboClub);
    }

    /// <summary>
    /// The purchase as the purchase policies leave it, from <paramref name="proposed"/>; a refusal
    /// is thrown with its error and reason, before any money moves.
    /// </summary>
    private async Task<PurchaseDecision> DecideAsync(
        PurchaseRequest request,
        PurchaseDecision proposed,
        CancellationToken ct
    )
    {
        var decision = await _policies.DecidePurchaseAsync(request, proposed, ct);

        if (!decision.Allowed)
            throw new CatalogPurchaseException(decision.Error, refusal: decision.Reason);

        return decision;
    }

    /// <summary>The offer's own price for <paramref name="quantity"/>, <paramref name="units"/> given.</summary>
    private static PurchaseDecision Priced(CatalogOfferSnapshot offer, int quantity, int units) =>
        new()
        {
            CostCredits = offer.CostCredits * quantity,
            CostSilver = offer.CostSilver * quantity,
            CostActivityPoints = offer.CostCurrency * quantity,
            Units = units,
        };

    /// <summary>
    /// A purchase a plugin hands over (<see cref="IPurchaseFulfilment"/>): its price is taken once,
    /// then the plugin gives it; when the plugin throws, the price goes back and the buyer gets the
    /// purchase error.
    /// </summary>
    private async Task FulfilByPluginAsync(
        IPurchaseFulfilment fulfilment,
        PurchaseRequest request,
        CatalogOfferSnapshot offer,
        PurchaseDecision decision,
        MovementCause cause,
        CancellationToken ct
    )
    {
        ThrowUnlessBought(
            await _grainFactory.BuyUnrecordedAsync(
                request.PlayerId,
                ToDebitRequests(decision, offer),
                cause,
                async _ =>
                {
                    try
                    {
                        await fulfilment.FulfilAsync(request, decision, ct);

                        return offer;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(
                            ex,
                            "Offer {OfferId} was charged to player {PlayerId} but {Fulfilment} could not hand it over; refunding",
                            offer.Id,
                            request.PlayerId,
                            fulfilment.GetType().Name
                        );

                        if (ex is CatalogPurchaseException or OperationCanceledException)
                            throw;

                        throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
                    }
                },
                _logger,
                ct
            )
        );
    }

    /// <summary>What the purchase takes out of the wallet, one request per currency it costs.</summary>
    private static List<WalletDebitRequest> ToDebitRequests(
        PurchaseDecision decision,
        CatalogOfferSnapshot offer
    ) =>
        (
            offer with
            {
                CostCredits = decision.CostCredits,
                CostSilver = decision.CostSilver,
                CostCurrency = decision.CostActivityPoints,
            }
        ).ToDebitRequests(1);

    private static PurchaseCompletedEvent Completed(
        PurchaseRequest request,
        PurchaseDecision decision,
        int units,
        ImmutableArray<RoomObjectId> itemIds
    ) =>
        new()
        {
            PlayerId = request.PlayerId,
            Kind = request.Kind,
            CatalogType = request.CatalogType,
            OfferId = request.Offer.Id,
            ProductCode = request.Offer.LocalizationId,
            Units = units,
            CostCredits = decision.CostCredits,
            CostSilver = decision.CostSilver,
            CostActivityPoints = decision.CostActivityPoints,
            ActivityPointType = request.Offer.ActivityPointType,
            GivesCreditFurni = request.Offer.Products.Any(x =>
                x.ClassName is { } name && CreditFurniValue.TryParse(name, out _)
            ),
            GiftReceiverId = request.GiftReceiverId,
            ItemIds = itemIds,
        };

    /// <summary>
    /// Takes the price and hands over what it buys, or throws the refusal the client shows. Null
    /// for a purchase that landed without its answer.
    /// </summary>
    private async Task<T?> BuyAsync<T>(
        List<WalletDebitRequest> price,
        ImmutableArray<OwedPart> parts,
        MovementCause cause,
        Func<MovementCause, Task<T?>> handOver,
        CancellationToken ct
    )
        where T : class
    {
        var purchase = await _grainFactory.BuyAsync(
            this.GetPlayerId(),
            price,
            parts,
            cause,
            handOver,
            _logger,
            ct
        );

        ThrowUnlessBought(purchase);

        return purchase.Goods;
    }

    private static void ThrowUnlessBought<T>(PurchaseResult<T> purchase)
        where T : class
    {
        if (!purchase.IsBought)
            throw purchase.Debit.Succeeded
                ? new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed)
                : CreateInsufficientBalanceException(purchase.Debit);
    }

    public async Task ResumePurchaseAsync(string operationId, CancellationToken ct)
    {
        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var playerId = this.GetPlayerId();
        var charge = await dbCtx
            .OpenCharges.AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.OperationId == operationId && x.PlayerEntityId == playerId.Value,
                ct
            );

        // Closed since, or nothing of it handed over yet: that one is refunded, not resumed.
        if (charge is null || charge.HandedOver == 0)
            return;

        await _grainFactory.HandOverRestAsync(charge.ToSnapshot(), ct);

        _logger.LogInformation(
            "Player {PlayerId} was given what was still owed for {Cause} {CauseRef} (operation {OperationId})",
            playerId,
            charge.Cause,
            charge.CauseRef,
            operationId
        );
    }

    private static CatalogPurchaseException CreateInsufficientBalanceException(
        WalletDebitResult debitResult
    )
    {
        if (debitResult.Failure is null)
            return new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);

        if (debitResult.Failure.CurrencyKind.CurrencyType == CurrencyType.Credits)
        {
            return new CatalogPurchaseException(
                CatalogPurchaseErrorType.NotEnoughCredits,
                new CatalogBalanceFailure
                {
                    NotEnoughCredits = true,
                    NotEnoughActivityPoints = false,
                    ActivityPointType = 0,
                }
            );
        }

        if (debitResult.Failure.CurrencyKind.CurrencyType == CurrencyType.ActivityPoints)
        {
            return new CatalogPurchaseException(
                CatalogPurchaseErrorType.NotEnoughActivityPoints,
                new CatalogBalanceFailure
                {
                    NotEnoughCredits = false,
                    NotEnoughActivityPoints = true,
                    ActivityPointType = debitResult.Failure.CurrencyKind.ActivityPointType ?? -1,
                }
            );
        }

        return new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
    }
}
