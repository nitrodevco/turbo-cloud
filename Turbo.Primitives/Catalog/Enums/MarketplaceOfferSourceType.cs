namespace Turbo.Primitives.Catalog.Enums;

/// <summary>
/// The marketplace search's "Type" filter (client build 116, <c>offer_source_dropmenu</c>; the
/// client's <c>UnknownClass_7fc0cb</c>). In Habbo the collectibles are its NFT offers, which Turbo
/// has none of: here they are the limited editions, the numbered furni the rest of Turbo calls
/// collectibles too. The client filters nothing itself.
/// </summary>
public enum MarketplaceOfferSourceType
{
    All = 0,

    /// <summary>Limited editions only: a floor furni with a serial number.</summary>
    Collectibles = 1,

    /// <summary>Everything but the limited editions.</summary>
    Furni = 2,
}
