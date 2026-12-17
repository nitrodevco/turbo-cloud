namespace Turbo.Admin.Api.Contracts;

/// <summary>One page as the editor shows it: everything it sets, and its offers in the order it lists them.</summary>
public sealed record CatalogPageDetail(
    int Id,
    int? ParentId,
    string Localization,
    string? Name,
    int Icon,
    string Layout,
    string[] ImageData,
    string[] TextData,
    string Display,
    CatalogOfferItem[] Offers,
    bool FolderOnly,
    int MinRank = 1,
    string? RequiredNode = null,
    bool SafeFromImports = false
);
