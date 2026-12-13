using Orleans;

namespace Turbo.Primitives.Catalog.Marketplace;

/// <summary>One day of a <see cref="MarketplacePublicStatsSnapshot"/>'s history.</summary>
[GenerateSerializer, Immutable]
public sealed record MarketplacePublicDayStats
{
    /// <summary>Days from today: -1 is yesterday.</summary>
    [Id(0)]
    public required int DayOffset { get; init; }

    [Id(1)]
    public required int AveragePrice { get; init; }

    [Id(2)]
    public required int SoldItems { get; init; }

    /// <summary>The credits the day's sales were made for.</summary>
    [Id(3)]
    public required int CreditSum { get; init; }

    /// <summary>Listed that day.</summary>
    [Id(4)]
    public required int OpenOffers { get; init; }
}
