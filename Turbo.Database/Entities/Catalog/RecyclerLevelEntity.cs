using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Turbo.Database.Entities.Catalog;

/// <summary>
/// One level of the recycler's prize table: its number, which the client names it by
/// (<c>recycler.prizes.category.&lt;level&gt;</c>), and its odds. The furni of the level are
/// <see cref="RecyclerPrizeEntity"/> rows with its number.
/// </summary>
[Table("recycler_levels")]
[Index(nameof(Level), IsUnique = true)]
public class RecyclerLevelEntity : TurboEntity
{
    /// <summary>1 is the most common level; the client has a star for 1 to 8.</summary>
    [Column("level")]
    public required int Level { get; set; }

    /// <summary>
    /// A recycle gives a prize of this level one time in this many, asked from the highest level
    /// down; the lowest level takes every recycle no higher level took, whatever its odds.
    /// </summary>
    [Column("odds")]
    public required int Odds { get; set; }
}
