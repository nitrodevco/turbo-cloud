namespace Turbo.Admin.Content.Sections;

/// <summary>
/// A currency in a plugin's <c>content/currencies.json</c>: the name <c>:give</c> takes it by,
/// its type (<c>credits</c>, <c>silver</c>, <c>emeralds</c> or <c>activity_points</c>), the
/// number the client shows activity points by (0 is duckets, 5 diamonds), and whether it is on
/// (yes when left out). Its key is what it is, not its name: its type, and for activity points
/// their number (<c>activity_points:5</c>).
/// </summary>
internal sealed record CurrencyContentItem(
    string? Name,
    string? Type,
    int? ActivityPointType,
    bool? Enabled
);
