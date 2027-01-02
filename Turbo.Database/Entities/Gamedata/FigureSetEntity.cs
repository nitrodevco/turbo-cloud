using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Turbo.Database.Entities.Gamedata;

/// <summary>
/// A piece of clothing. Its id is the number a figure names it by (<c>hr-100</c>), one of a kind
/// across every kind of clothing: chosen when the row is made (Habbo's own number when no piece
/// has it, else the next free one) and never generated.
/// </summary>
[Table("figure_sets")]
[Index(nameof(Type))]
[Index(nameof(Name), IsUnique = true)]
public class FigureSetEntity : TurboEntity
{
    public const int HIDDEN_LAYERS_MAX_LENGTH = 255;
    public const int NAME_MAX_LENGTH = 160;

    /// <summary>The kind of clothing it is (<see cref="FigureSetTypeEntity.Type"/>).</summary>
    [Column("type")]
    [MaxLength(FigurePartEntity.TYPE_MAX_LENGTH)]
    public required string Type { get; set; }

    /// <summary><c>M</c>, <c>F</c> or <c>U</c> for both.</summary>
    [Column("gender")]
    [MaxLength(1)]
    public required string Gender { get; set; }

    /// <summary>The club level that may wear it: 0 none, 1 club, 2 VIP.</summary>
    [Column("club")]
    public int Club { get; set; }

    [Column("colorable")]
    public bool Colorable { get; set; }

    [Column("selectable")]
    public bool Selectable { get; set; }

    [Column("preselectable")]
    public bool Preselectable { get; set; }

    /// <summary>Whether it is worn only by who owns it (a clothing furni's).</summary>
    [Column("sellable")]
    public bool Sellable { get; set; }

    /// <summary>The part types it hides while worn, split by commas; empty for none.</summary>
    [Column("hidden_layers")]
    [MaxLength(HIDDEN_LAYERS_MAX_LENGTH)]
    public required string HiddenLayers { get; set; }

    /// <summary>
    /// What a content pack calls a piece of the hotel's own, whose number is this hotel's alone;
    /// null for one of Habbo's. The client never sees it.
    /// </summary>
    [Column("name")]
    [MaxLength(NAME_MAX_LENGTH)]
    public string? Name { get; set; }

    /// <summary>The parts it is drawn from, in <see cref="FigureSetPartEntity.Position"/> order.</summary>
    public List<FigureSetPartEntity>? Parts { get; set; }
}
