using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Players;

namespace Turbo.Database.Entities.Catalog;

/// <summary>
/// What the catalogue's new additions page listed when the player last opened it: one row per
/// player, so that a full page costs no row per offer and player.
/// </summary>
[Table("player_catalog_additions")]
[Index(nameof(PlayerEntityId), IsUnique = true)]
public class PlayerCatalogAdditionsEntity : TurboEntity
{
    [Column("player_id")]
    public required int PlayerEntityId { get; set; }

    /// <summary>The offers' ids, comma-separated.</summary>
    [Column("offer_ids", TypeName = "longtext")]
    public required string OfferIds { get; set; }

    [ForeignKey(nameof(PlayerEntityId))]
    public required PlayerEntity PlayerEntity { get; set; }
}
