namespace Turbo.Admin.Content.Sections;

/// <summary>
/// A prize of the recycler in a pack's <c>content/recycler-prizes.json</c>: the level it is a
/// prize of and the furni's classname. Its key is both (<c>3:eco_table1</c>), so a pack adds
/// prizes to a level another pack or the hotel made.
/// </summary>
internal sealed record RecyclerPrizeContentItem(int? Level, string? Furni);
