namespace Turbo.Admin.Content.Sections;

/// <summary>
/// A room category of the navigator in a plugin's <c>content/navigator-categories.json</c>: its
/// name (its key, and the category's search code), then what the panel's Navigator page sets for
/// one. Left out, a category is shown, for every rank (1), not staff only, not automatic, and
/// first in order (0).
/// </summary>
internal sealed record NavigatorCategoryContentItem(
    string? Name,
    bool? Visible,
    bool? StaffOnly,
    int? MinRank,
    string? RequiredNode,
    int? Order,
    bool? Automatic,
    string? AutomaticCategory,
    string? GlobalCategory
);
