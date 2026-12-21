using System;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// A featured item of the front page in a plugin's content: its title, its promo picture (a
/// path the client puts after <c>image.library.url</c>, which no pack brings the file of), when
/// it comes off (UTC; never when left out), and the one thing it opens. That is a
/// <see cref="Page"/> by its internal name, the <see cref="Offer"/> of that name on such a page
/// (an offer has no id two hotels share), or a <see cref="Product"/> code.
/// </summary>
internal sealed record CatalogFeaturedContentItem(
    string? Title,
    string? Image,
    string? Page,
    string? Offer,
    string? Product,
    DateTime? Expires
);
