using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Assets;

namespace Turbo.Database.Entities.Gamedata;

/// <summary>
/// A part clothing is drawn from, by its type and number (<c>ch</c> 3001): the pair the client
/// builds a picture's name from (<c>h_std_ch_3001_0_0</c>), so no two parts share one. A part has
/// at most one library that draws it, and the figure map is written from these rows. A part whose
/// number another library had first is given the next free one; the number it had where it came
/// from is kept beside it (<see cref="FileId"/>, <see cref="HabboId"/>), and its library's
/// pictures are renamed to the new one as the library is kept.
/// </summary>
[Table("figure_parts")]
[Index(nameof(Type), nameof(Number), IsUnique = true)]
[Index(nameof(Type), nameof(HabboId))]
[Index(nameof(Library))]
public class FigurePartEntity : TurboEntity
{
    public const int TYPE_MAX_LENGTH = 8;

    [Column("type")]
    [MaxLength(TYPE_MAX_LENGTH)]
    public required string Type { get; set; }

    /// <summary>The number the hotel's figure data, figure map and libraries know it by.</summary>
    [Column("part_id")]
    public required int Number { get; set; }

    /// <summary>The clothing bundle that draws it; null while none does.</summary>
    [Column("library")]
    [MaxLength(AssetBundleEntity.NAME_MAX_LENGTH)]
    public string? Library { get; set; }

    /// <summary>The number it has in its library's file as that was taken in; null without a library.</summary>
    [Column("file_id")]
    public int? FileId { get; set; }

    /// <summary>Habbo's number for it, when Habbo's figure data or figure map names it; null for the hotel's own.</summary>
    [Column("habbo_id")]
    public int? HabboId { get; set; }

    /// <summary>
    /// Whether the figure map lists it under its library: each part Habbo's map lists, and every
    /// part an uploaded library's file holds. A part only a Habbo library's file holds is not
    /// listed, as it is not in Habbo's map either.
    /// </summary>
    [Column("listed")]
    public bool Listed { get; set; }
}
