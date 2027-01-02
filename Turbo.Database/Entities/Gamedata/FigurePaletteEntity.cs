using System.ComponentModel.DataAnnotations.Schema;

namespace Turbo.Database.Entities.Gamedata;

/// <summary>
/// A palette of the hotel's figure data: the colours a kind of clothing is coloured from. It is
/// nothing but its number, which is the row's id: the one a colour or a kind of clothing named
/// when the row was made, never generated. Habbo's palette of a number and the hotel's are the
/// same palette, as a kind of clothing's are; it is a colour's number that is one of a kind.
/// </summary>
[Table("figure_palettes")]
public class FigurePaletteEntity : TurboEntity;
