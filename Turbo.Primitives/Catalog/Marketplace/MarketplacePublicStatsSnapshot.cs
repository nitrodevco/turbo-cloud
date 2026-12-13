using System;
using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Catalog.Marketplace;

/// <summary>
/// One furni type's marketplace figures as the public Web API gives them (Habbo's OpenAPI
/// document, <c>POST /api/public/marketplace/stats/batch</c>): today's sales so far, the average
/// sale price, the open offers and their lowest price, and the days of the history.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record MarketplacePublicStatsSnapshot
{
    /// <summary>The furni's class name, as it was asked for.</summary>
    [Id(0)]
    public required string Item { get; init; }

    /// <summary>The day (UTC) the figures are of.</summary>
    [Id(1)]
    public required DateTime StatsDate { get; init; }

    /// <summary>Days before today on which the furni was sold or listed, oldest first.</summary>
    [Id(2)]
    public required ImmutableArray<MarketplacePublicDayStats> History { get; init; }

    /// <summary>Sold today.</summary>
    [Id(3)]
    public required int SoldItemCount { get; init; }

    /// <summary>The credits today's sales were made for.</summary>
    [Id(4)]
    public required int CreditSum { get; init; }

    /// <summary>The average sale price over the marketplace's average price period.</summary>
    [Id(5)]
    public required int AveragePrice { get; init; }

    /// <summary>Listed today.</summary>
    [Id(6)]
    public required int TotalOpenOffers { get; init; }

    /// <summary>Open at this moment.</summary>
    [Id(7)]
    public required int CurrentOpenOffers { get; init; }

    /// <summary>The lowest price among the open offers, 0 when there is none.</summary>
    [Id(8)]
    public required int CurrentPrice { get; init; }

    [Id(9)]
    public required int HistoryLimitInDays { get; init; }
}
