using Orleans;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Catalog.Marketplace;

/// <summary>
/// A private marketplace offer (client build 116): an offer one player makes to one friend, as the
/// private offer lists draw it, with who it is from and to. The client names them by id from its
/// own friend list.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record MarketplacePrivateOfferSnapshot
{
    [Id(0)]
    public required PlayerId RecipientId { get; init; }

    [Id(1)]
    public required PlayerId SellerId { get; init; }

    /// <summary>The offer itself; its time left is 0, as a private offer does not expire.</summary>
    [Id(2)]
    public required MarketplaceOfferSnapshot Offer { get; init; }
}
