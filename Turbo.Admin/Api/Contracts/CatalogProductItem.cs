namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// What an offer gives: its type (floor, wall, badge, effect, robot, club, pet), the furniture
/// definition and its class name and sprite for an item, the extra parameter, how many, the
/// limited series it is sold as, and a membership's type and days, or the furni a Builders Club
/// upgrade adds to the limit.
/// </summary>
public sealed record CatalogProductItem(
    int Id,
    string Type,
    int? DefinitionId,
    string? DefinitionName,
    int? SpriteId,
    string? ExtraParam,
    int Quantity,
    CatalogLimitedItem? Limited,
    string? SubscriptionType,
    int SubscriptionDays,
    int FurniLimitIncrease
);
