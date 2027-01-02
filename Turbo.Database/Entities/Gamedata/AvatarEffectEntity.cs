using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Assets;

namespace Turbo.Database.Entities.Gamedata;

/// <summary>
/// An avatar effect the hotel has. Its id is the number the client knows the effect by (the
/// effect map's id, the <c>fx.n</c> its library's animation is named, the id in every packet),
/// one of a kind: chosen when the row is made (the number the effect arrives with when no effect
/// has it, else the next free one) and never generated.
/// </summary>
[Table("avatar_effects")]
[Index(nameof(Library), IsUnique = true)]
[Index(nameof(HabboId), IsUnique = true)]
public class AvatarEffectEntity : TurboEntity
{
    /// <summary>
    /// The effect bundle that draws it (<see cref="AssetBundleEntity.Name"/>). One library is one
    /// effect: the client loads a library for the first effect its map lists it under, and skips
    /// it for any other.
    /// </summary>
    [Column("library")]
    [MaxLength(AssetBundleEntity.NAME_MAX_LENGTH)]
    public required string Library { get; set; }

    /// <summary>
    /// Habbo's number for the effect, which Habbo's releases name it by; null for one of the
    /// hotel's own. It differs from the id when the hotel had taken Habbo's number first.
    /// </summary>
    [Column("habbo_id")]
    public int? HabboId { get; set; }

    /// <summary>Seconds one use of the effect lasts; null for the hotel's usual length.</summary>
    [Column("duration_seconds")]
    public int? DurationSeconds { get; set; }
}
