namespace Turbo.Admin.Content.Sections;

/// <summary>
/// A level of the recycler's prize table in a plugin's <c>content/recycler-levels.json</c>: its
/// number (1 is the most common; the client names and stars eight) and its odds, one recycle in
/// that many. Its key is its number.
/// </summary>
internal sealed record RecyclerLevelContentItem(int? Level, int? Odds);
