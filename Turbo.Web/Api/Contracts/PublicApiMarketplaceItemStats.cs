namespace Turbo.Web.Api.Contracts;

/// <summary>
/// One furni's marketplace figures, in the order of Habbo's own answer (2026-12-13), which
/// carries a null <c>extraData</c> the document does not list.
/// </summary>
public sealed record PublicApiMarketplaceItemStats(
    string Item,
    string? ExtraData,
    string StatsDate,
    PublicApiMarketplaceDay[] History,
    int SoldItemCount,
    int CreditSum,
    int AveragePrice,
    int TotalOpenOffers,
    int CurrentOpenOffers,
    int CurrentPrice,
    int HistoryLimitInDays
);
