namespace Turbo.Catalog.Configuration;

/// <summary>One level of the recycler's prize table.</summary>
public sealed class RecyclerPrizeLevelConfig
{
    /// <summary>
    /// The level's number, 1 the most common. The client names it from
    /// <c>recycler.prizes.category.&lt;level&gt;</c> and has a star for levels 1 to 8.
    /// </summary>
    public int Level { get; init; }

    /// <summary>
    /// A recycle gives a prize of this level one time in this many, asked from the highest level
    /// down; the lowest level takes every recycle no higher level took, whatever its odds.
    /// </summary>
    public int Odds { get; init; } = 1;

    /// <summary>
    /// The furni of this level, by definition name. A name the hotel has no furni for is left
    /// out, and a level left with none is not offered.
    /// </summary>
    public string[] Furni { get; init; } = [];
}
