using System;
using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Rooms;

namespace Turbo.Primitives.Catalog.Grains;

public partial interface ICatalogPurchaseGrain : IGrainWithIntegerKey
{
    public Task<CatalogPurchaseResult> PurchaseOfferFromCatalogAsync(
        CatalogType catalogType,
        int offerId,
        string extraParam,
        int quantity,
        CancellationToken ct
    );

    /// <summary>
    /// Buys an offer for another player and has their inventory wrap it as the buyer chose.
    /// Throws <c>CatalogPurchaseException</c> when it cannot be given (with
    /// <c>ReceiverNotFound</c> for a name nobody has).
    /// </summary>
    public Task<CatalogOfferSnapshot> PurchaseOfferAsGiftAsync(
        CatalogGiftRequest request,
        CancellationToken ct
    );

    /// <summary>
    /// Charges the room-ad offer and starts (or extends) a promoted event in the player's room.
    /// Throws <c>CatalogPurchaseException</c> when the offer, room or balance is not valid.
    /// </summary>
    public Task<CatalogOfferSnapshot> PurchaseRoomAdAsync(
        int offerId,
        RoomId roomId,
        int categoryId,
        string name,
        string description,
        bool extended,
        TimeSpan duration,
        CancellationToken ct
    );

    /// <summary>The club gift shelf as it stands for this player.</summary>
    public Task<ClubGiftInfoSnapshot> GetClubGiftInfoAsync(CancellationToken ct);

    /// <summary>
    /// Spends one of this player's club gifts on the offer with this product code, and hands
    /// them what it holds. Throws a <c>CatalogPurchaseException</c> when they may not have it.
    /// </summary>
    public Task<CatalogOfferSnapshot> ClaimClubGiftAsync(string productCode, CancellationToken ct);

    /// <summary>
    /// Hands over what is still owed of a purchase that was partly handed over (docs/purchases.md).
    /// Nothing when it is closed by now, or when none of it was. Throws when a part still cannot
    /// be given: it stays owed.
    /// </summary>
    public Task ResumePurchaseAsync(string operationId, CancellationToken ct);
}
