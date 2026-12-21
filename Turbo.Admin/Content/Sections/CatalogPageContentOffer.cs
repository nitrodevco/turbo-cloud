using System.Collections.Immutable;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// One offer of a page in a pack. <see cref="Name"/> is its name key, the classname of the furni
/// it gives first when left out. <see cref="Credits"/> is its price in credits and
/// <see cref="Points"/> its second price, in the currency <see cref="Currency"/> names by its
/// key (<c>activity_points:5</c>), since a currency's id is each hotel's own. A badge, a bot, a
/// pet or a membership is bought one at a time and a membership is never a gift, whatever the
/// pack says. <see cref="ClubGiftDays"/> makes it a club gift, claimed after that many days of
/// membership. A limited series is the hotel's to start: a pack's offer has none.
/// </summary>
internal sealed record CatalogPageContentOffer(
    string? Name,
    int? Credits,
    string? Currency,
    int? Points,
    bool? CanGift,
    bool? CanBundle,
    int? ClubLevel,
    bool? Visible,
    int? ClubGiftDays,
    ImmutableArray<CatalogPageContentProduct>? Products
);
