using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Turbo.Database.Entities.Catalog;

/// <summary>
/// One furni the recycler gives at a level of its prize table. The furni is named by classname
/// and looked up when the table is read, so a prize whose furni the hotel no longer has is left
/// out rather than given, and its level by number, so a level and its prizes can come from
/// different plugins.
/// </summary>
[Table("recycler_prizes")]
[Index(nameof(Level), nameof(Furni), IsUnique = true)]
public class RecyclerPrizeEntity : TurboEntity
{
    public const int FURNI_MAX_LENGTH = 255;

    /// <summary>The number of the <see cref="RecyclerLevelEntity"/> it is a prize of.</summary>
    [Column("level")]
    public required int Level { get; set; }

    /// <summary>The furni's classname (<c>furniture_definitions.name</c>).</summary>
    [Column("furni")]
    [MaxLength(FURNI_MAX_LENGTH)]
    public required string Furni { get; set; }
}
