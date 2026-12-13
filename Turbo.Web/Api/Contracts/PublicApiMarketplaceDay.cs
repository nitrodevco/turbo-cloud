namespace Turbo.Web.Api.Contracts;

/// <summary>One day of a furni's marketplace history; Habbo writes its numbers as text.</summary>
public sealed record PublicApiMarketplaceDay(
    string DayOffset,
    string AveragePrice,
    string TotalSoldItems,
    string TotalCreditSum,
    string TotalOpenOffers
);
