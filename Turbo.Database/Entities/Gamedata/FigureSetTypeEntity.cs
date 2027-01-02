using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Turbo.Database.Entities.Gamedata;

/// <summary>
/// A kind of clothing (<c>hr</c>, <c>ch</c>...): the palette its pieces are coloured from, and
/// who must wear one. The client's avatar render library fixes which kinds there are, so a kind is
/// known by its type and shared by whoever names it.
/// </summary>
[Table("figure_set_types")]
[Index(nameof(Type), IsUnique = true)]
[Index(nameof(FigurePaletteEntityId))]
public class FigureSetTypeEntity : TurboEntity
{
    [Column("type")]
    [MaxLength(FigurePartEntity.TYPE_MAX_LENGTH)]
    public required string Type { get; set; }

    [Column("palette_id")]
    public required int FigurePaletteEntityId { get; set; }

    /// <summary>A boy without the club must wear one.</summary>
    [Column("mand_m_0")]
    public bool MandatoryMale { get; set; }

    /// <summary>A girl without the club must wear one.</summary>
    [Column("mand_f_0")]
    public bool MandatoryFemale { get; set; }

    /// <summary>A boy in the club must wear one.</summary>
    [Column("mand_m_1")]
    public bool MandatoryMaleClub { get; set; }

    /// <summary>A girl in the club must wear one.</summary>
    [Column("mand_f_1")]
    public bool MandatoryFemaleClub { get; set; }

    [ForeignKey(nameof(FigurePaletteEntityId))]
    public FigurePaletteEntity? Palette { get; set; }
}
