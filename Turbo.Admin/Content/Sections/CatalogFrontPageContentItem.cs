namespace Turbo.Admin.Content.Sections;

/// <summary>
/// The catalog's front page in a plugin's <c>content/catalog-front-page.json</c>, the section's
/// one item: its featured items in the order they are placed, the first large on the left.
/// </summary>
internal sealed record CatalogFrontPageContentItem(CatalogFeaturedContentItem[]? Featured);
