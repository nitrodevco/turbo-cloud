using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Turbo.Database.Entities.Gamedata;

/// <summary>
/// One part a piece of clothing is drawn from, and how the piece draws it. The part is a row of
/// its own (<see cref="FigurePartEntity"/>) because pieces share them: a recoloured piece names
/// the parts of the one it was made from.
/// </summary>
[Table("figure_set_parts")]
[Index(nameof(FigureSetEntityId), nameof(Position))]
[Index(nameof(FigurePartEntityId))]
public class FigureSetPartEntity : TurboEntity
{
    [Column("set_id")]
    public int FigureSetEntityId { get; set; }

    [Column("part_id")]
    public int FigurePartEntityId { get; set; }

    /// <summary>Where it comes among the piece's parts, as its record lists them.</summary>
    [Column("position")]
    public int Position { get; set; }

    [Column("colorable")]
    public bool Colorable { get; set; }

    /// <summary>The record's <c>index</c>.</summary>
    [Column("layer_index")]
    public int Index { get; set; }

    /// <summary>Which of the piece's colours it takes; 0 for none.</summary>
    [Column("color_index")]
    public int ColorIndex { get; set; }

    /// <summary>Only a pet's part has one.</summary>
    [Column("palette_map_id")]
    public int? PaletteMapId { get; set; }

    /// <summary>Only a pet's part has one.</summary>
    [Column("breed")]
    public int? Breed { get; set; }

    [ForeignKey(nameof(FigureSetEntityId))]
    public FigureSetEntity? Set { get; set; }

    [ForeignKey(nameof(FigurePartEntityId))]
    public FigurePartEntity? Part { get; set; }
}
