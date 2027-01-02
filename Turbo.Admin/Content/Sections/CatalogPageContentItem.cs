using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Turbo.Primitives.Catalog.Enums;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// One catalog page in a pack, whole: what the page says and shows, and the offers on it in
/// their order. <see cref="Name"/> is the page's internal name, its key. <see cref="Parent"/> is
/// the internal name of the page it is first put under, one of the pack's own or the hotel's;
/// left out, or naming a page the hotel has not, it becomes a tab. <see cref="Icon"/> is the
/// number of one of Habbo's icons; a page with an icon of its own brings it as
/// <c>catalog-pages/&lt;name&gt;/icon.png</c> instead, and <see cref="IconHash"/> is that file's
/// hash, which no pack's list says: the number such an icon has is each hotel's own.
/// </summary>
internal sealed record CatalogPageContentItem(
    string? Name,
    string? Parent,
    string? Title,
    string? Layout,
    int? Icon,
    string? IconHash,
    ImmutableArray<string>? Images,
    ImmutableArray<string>? Texts,
    [property: JsonConverter(typeof(JsonStringEnumConverter<CatalogPageDisplay>))]
        CatalogPageDisplay? Display,
    bool? FolderOnly,
    int? MinRank,
    string? RequiredNode,
    ImmutableArray<CatalogPageContentOffer>? Offers
);
