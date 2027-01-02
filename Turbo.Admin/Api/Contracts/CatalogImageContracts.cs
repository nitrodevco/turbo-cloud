using System;

namespace Turbo.Admin.Api.Contracts;

/// <summary>A catalog page that shows a picture.</summary>
public sealed record CatalogImagePage(int Id, string Title);

/// <summary>
/// A catalog picture: a file in <c>c_images/catalogue</c>, <see cref="Name"/> as a page gives it (its
/// <c>image_data</c>, the file without <c>.gif</c>), its size and when it was written, the pages
/// that show it, and what else does (<see cref="Elsewhere"/>, by title: a front page item, a
/// notice, a wallpaper for sale).
/// </summary>
public sealed record CatalogImageItem(
    string Name,
    string File,
    long Size,
    DateTime? UpdatedAtUtc,
    CatalogImagePage[] Pages,
    string[] Elsewhere
);

/// <summary>A page of the catalog pictures, with how many match in all.</summary>
public sealed record CatalogImagesResponse(int Total, CatalogImageItem[] Items);
