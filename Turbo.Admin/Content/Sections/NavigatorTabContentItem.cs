namespace Turbo.Admin.Content.Sections;

/// <summary>
/// A tab along the navigator's top in a plugin's <c>content/navigator-tabs.json</c>: its search
/// code (its key, such as <c>hotel_view</c>), whether it is shown (yes when left out) and where
/// it comes among the tabs (0 when left out).
/// </summary>
internal sealed record NavigatorTabContentItem(string? SearchCode, bool? Visible, int? Order);
