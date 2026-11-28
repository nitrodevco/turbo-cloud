using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Turbo.Database.Entities.Players;

/// <summary>
/// A piece of clothing a player owns: a figure set the figure data marks as sold, which the
/// player may wear once they have it. A set bound from a numbered (limited) clothing furni keeps
/// the furni's number and the size of its series, which the room's user packets show for whoever
/// wears it (<c>avatar_collectibles</c>); zero for clothing that is not numbered.
/// </summary>
[Table("player_figure_sets")]
[Index(nameof(PlayerEntityId), nameof(SetId), IsUnique = true)]
public class PlayerFigureSetEntity : TurboEntity
{
    [Column("player_id")]
    public required int PlayerEntityId { get; set; }

    [Column("set_id")]
    public required int SetId { get; set; }

    /// <summary>The number of the limited furni the set was bound from; 0 when not numbered.</summary>
    [Column("serial_number")]
    public int SerialNumber { get; set; }

    /// <summary>How many that furni's series has; 0 when not numbered or not known.</summary>
    [Column("series_size")]
    public int SeriesSize { get; set; }

    [ForeignKey(nameof(PlayerEntityId))]
    public PlayerEntity? PlayerEntity { get; set; }
}
