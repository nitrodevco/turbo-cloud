using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Turbo.Database.Entities.Gamedata;

/// <summary>
/// A colour of a palette. Its id is the number a figure names it by (<c>hr-100-45</c>), one of a
/// kind across every palette: chosen when the row is made and never generated.
/// </summary>
[Table("figure_colors")]
[Index(nameof(FigurePaletteEntityId))]
public class FigureColorEntity : TurboEntity
{
    public const int HEX_LENGTH = 6;

    [Column("palette_id")]
    public required int FigurePaletteEntityId { get; set; }

    /// <summary>Where it comes in its palette.</summary>
    [Column("sort_index")]
    public int Index { get; set; }

    /// <summary>The club level that may wear it: 0 none, 1 club, 2 VIP.</summary>
    [Column("club")]
    public int Club { get; set; }

    [Column("selectable")]
    public bool Selectable { get; set; }

    /// <summary>Six hex digits, without a <c>#</c>.</summary>
    [Column("hex")]
    [MaxLength(HEX_LENGTH)]
    public required string Hex { get; set; }

    [ForeignKey(nameof(FigurePaletteEntityId))]
    public FigurePaletteEntity? Palette { get; set; }
}
