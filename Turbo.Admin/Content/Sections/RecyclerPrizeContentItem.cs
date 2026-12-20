namespace Turbo.Admin.Content.Sections;

/// <summary>
/// A prize of the recycler in a plugin's <c>content/recycler-prizes.json</c>: the level it is a
/// prize of and the furni's classname. Its key is both (<c>3:eco_table1</c>), so a plugin adds
/// prizes to a level another plugin or the hotel made.
/// </summary>
internal sealed record RecyclerPrizeContentItem(int? Level, string? Furni);
