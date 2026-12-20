namespace Turbo.Catalog.Content;

/// <summary>
/// The catalog's root in a plugin's <c>content/catalog-root.json</c>: the page every tab is
/// under. Its title, its internal name (none when left out), its icon (0 when left out) and its
/// layout.
/// </summary>
internal sealed record CatalogRootContentItem(
    string? Title,
    string? Name,
    int? Icon,
    string? Layout
);
