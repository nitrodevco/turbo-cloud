using System.Text.Json.Serialization;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Players.Enums;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// One thing an offer gives in a pack: a floor item when <see cref="Type"/> is left out.
/// <see cref="Furni"/> names the furni given, or the item a bot or a pet is named by, by its
/// classname, since a furni's id is each hotel's own. <see cref="Param"/> is the product's extra
/// parameter (a badge's code, an effect's id, a bot's figure, a pet's type), with the hotel's own
/// effects, pets and clothing named in braces
/// (<see cref="Turbo.Primitives.Packs.ContentNumbers"/>), and <see cref="Amount"/> how many are
/// given, 1 when left out. A membership says which
/// (<see cref="Subscription"/>) and for how many <see cref="Days"/>.
/// </summary>
internal sealed record CatalogPageContentProduct(
    [property: JsonConverter(typeof(JsonStringEnumConverter<ProductType>))] ProductType? Type,
    string? Furni,
    string? Param,
    int? Amount,
    [property: JsonConverter(typeof(JsonStringEnumConverter<SubscriptionType>))]
        SubscriptionType? Subscription,
    int? Days
);
