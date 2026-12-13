namespace Turbo.Web.Api.Contracts;

/// <summary>The marketplace's figures for the furni a batch call named (<c>POST /api/public/marketplace/stats/batch</c>).</summary>
public sealed record PublicApiMarketplaceStats(
    string Status,
    PublicApiMarketplaceItemStats[] RoomItemData,
    PublicApiMarketplaceItemStats[] WallItemData
);
