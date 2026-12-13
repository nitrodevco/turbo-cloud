using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Catalog.Marketplace;

/// <summary>
/// The marketplace: players offer inventory furni for credits, others search the open offers and
/// buy them. An offered item leaves its seller's inventory until it is bought or taken back; a
/// sale's revenue (the price less the selling fee) waits until the seller redeems it.
/// </summary>
public interface IMarketplaceService
{
    /// <summary>
    /// Open public offers matching a search (Flash <c>GetMarketplaceOffersMessageComposer</c>); -1
    /// is no bound, and <paramref name="source"/> client build 116's "Type" filter.
    /// </summary>
    public Task<MarketplaceOfferPage> SearchOffersAsync(
        int minPrice,
        int maxPrice,
        string query,
        int sortType,
        bool combineUniques,
        MarketplaceOfferSourceType source,
        CancellationToken ct
    );

    /// <summary>The seller's offers of one category: 1 open, 2 sold, 3 expired.</summary>
    public Task<MarketplaceOwnOffers> GetOwnOffersAsync(
        PlayerId player,
        int category,
        CancellationToken ct
    );

    public Task<MarketplaceItemStatsSnapshot> GetItemStatsAsync(
        int category,
        int furniTypeId,
        string? extraData,
        CancellationToken ct
    );

    /// <summary>
    /// The public Web API's figures for furni named by class name, in the order asked, all read
    /// at once. A name that is no furni of <paramref name="productType"/> (floor or wall) is left
    /// out, as Habbo leaves it out; a closed marketplace has none.
    /// </summary>
    public Task<ImmutableArray<MarketplacePublicStatsSnapshot>> GetPublicStatsAsync(
        ProductType productType,
        ImmutableArray<string> itemNames,
        CancellationToken ct
    );

    public Task<MarketplaceCanMakeOffer> CanMakeOfferAsync(PlayerId player, CancellationToken ct);

    /// <summary>Offers inventory items (by the refs the client lists them under) at one price each.</summary>
    public Task<MarketplaceMakeOfferCode> MakeOfferAsync(
        PlayerId player,
        int price,
        ImmutableArray<int> itemRefs,
        CancellationToken ct
    );

    /// <summary>
    /// A private offer (client build 116): what <see cref="MakeOfferAsync"/> makes, for one friend of
    /// the seller's alone, who is the only one who may buy it; it does not expire.
    /// <see cref="MarketplaceMakeOfferCode.NotAFriend"/> when <paramref name="recipient"/> is not a
    /// friend, or is the seller.
    /// </summary>
    public Task<MarketplaceMakeOfferCode> MakePrivateOfferAsync(
        PlayerId player,
        int price,
        ImmutableArray<int> itemRefs,
        PlayerId recipient,
        CancellationToken ct
    );

    /// <summary>
    /// The player's private offers, newest first, at most the list limit: those made to them that
    /// are still open, or those they made, open and sold.
    /// </summary>
    public Task<ImmutableArray<MarketplacePrivateOfferSnapshot>> GetPrivateOffersAsync(
        PlayerId player,
        MarketplacePrivateOfferDirectionType direction,
        CancellationToken ct
    );

    /// <summary>
    /// Buys a private offer made to the player, as a public one is bought:
    /// <see cref="MarketplaceBuyResultCode.Bought"/>, <see cref="MarketplaceBuyResultCode.NotEnoughCredits"/>,
    /// or <see cref="MarketplaceBuyResultCode.SoldOut"/> for one that is not theirs to buy or not open.
    /// </summary>
    public Task<MarketplaceBuyResultCode> BuyPrivateOfferAsync(
        PlayerId player,
        int offerId,
        CancellationToken ct
    );

    /// <summary>Buys a batch of offer tokens; false when the credits are short or tokens are off.</summary>
    public Task<bool> BuyTokensAsync(PlayerId player, CancellationToken ct);

    /// <summary>Takes back an open or expired own offer, public or private: the item returns to the inventory.</summary>
    public Task<bool> CancelOfferAsync(PlayerId player, int offerId, CancellationToken ct);

    public Task<MarketplaceBuyResult> BuyOfferAsync(
        PlayerId player,
        int offerId,
        CancellationToken ct
    );

    /// <summary>
    /// Takes back every unsold own public offer, open or expired (Flash <c>recallAllOffers</c>): the
    /// items return to the inventory. Returns the offer ids taken back.
    /// </summary>
    public Task<ImmutableArray<int>> CancelAllOffersAsync(PlayerId player, CancellationToken ct);

    /// <summary>
    /// Takes back every open private offer the player made (client build 128's "Recall all" on
    /// "My private offers"), as <see cref="CancelAllOffersAsync"/> does the public ones: the items
    /// return to the inventory. Returns the offer ids taken back.
    /// </summary>
    public Task<ImmutableArray<int>> CancelAllPrivateOffersAsync(
        PlayerId player,
        CancellationToken ct
    );

    /// <summary>
    /// Clears the own offers of a clearable category (Flash <c>_-K1l.isClearable</c>: 2 sold,
    /// 3 expired); false for any other.
    /// </summary>
    public Task<bool> ClearOwnHistoryAsync(PlayerId player, int category, CancellationToken ct);

    /// <summary>The revenue of each sold offer not yet paid out, oldest sale first.</summary>
    public Task<ImmutableArray<int>> GetUnredeemedRevenueAsync(
        PlayerId player,
        CancellationToken ct
    );

    /// <summary>Pays out the revenue of the seller's sold offers; returns the credits paid.</summary>
    public Task<int> RedeemCreditsAsync(PlayerId player, CancellationToken ct);
}
