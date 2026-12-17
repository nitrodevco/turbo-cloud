using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Badges;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Players;

namespace Turbo.Database.Entities.Achievements;

/// <summary>
/// The resolution made on an achievement resolution furni: the level its owner picked to reach,
/// and by when. One row per furni, kept once it is reached or its time is up (the furni may be
/// in an inventory or an empty room then, and learns it from here when it is next placed or its
/// room loads) and removed with the furni.
/// </summary>
[Table("player_resolutions")]
[Index(nameof(PlayerEntityId), nameof(AchievementId))]
public class PlayerResolutionEntity
{
    [Key]
    [Column("item_id")]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public required int ItemEntityId { get; set; }

    /// <summary>Who made it. A furni handed on unfinished starts over with its next owner.</summary>
    [Column("player_id")]
    public required int PlayerEntityId { get; set; }

    [Column("achievement_id")]
    public required int AchievementId { get; set; }

    /// <summary>The level to reach, counting from one, and its badge when it was picked.</summary>
    [Column("level")]
    public required int Level { get; set; }

    [Column("badge_code")]
    [MaxLength(BadgeDefinitionEntity.BADGE_CODE_MAX_LENGTH)]
    public required string BadgeCode { get; set; }

    [Column("ends_at")]
    public required DateTime EndsAt { get; set; }

    /// <summary>When the level was reached, in time; null until then.</summary>
    [Column("reached_at")]
    public DateTime? ReachedAt { get; set; }

    [ForeignKey(nameof(ItemEntityId))]
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public FurnitureEntity? ItemEntity { get; set; }

    [ForeignKey(nameof(PlayerEntityId))]
    public PlayerEntity? PlayerEntity { get; set; }
}
