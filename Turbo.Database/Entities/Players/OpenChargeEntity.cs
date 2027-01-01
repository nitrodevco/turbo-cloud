using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Turbo.Primitives.Movements;

namespace Turbo.Database.Entities.Players;

/// <summary>
/// A price a player paid for something they do not have yet. The debit adds the row in its own
/// transaction; the transaction that makes what was bought deletes it, and so does the one that
/// gives the price back, so exactly one of the two can happen. A row left here is a purchase the
/// server did not finish: <c>OpenChargeRecovery</c> settles it.
/// </summary>
[Table("open_charges")]
[Index(nameof(PlayerEntityId))]
[Index(nameof(AttemptedAt))]
public class OpenChargeEntity
{
    /// <summary>The purchase's operation, which its movements carry too.</summary>
    [Key]
    [Column("operation_id")]
    [MaxLength(AssetMovement.MAX_OPERATION_ID_LENGTH)]
    public required string OperationId { get; set; }

    [Column("player_id")]
    public int PlayerEntityId { get; set; }

    [Column("cause")]
    [MaxLength(AssetMovement.MAX_CAUSE_LENGTH)]
    public string Cause { get; set; } = string.Empty;

    [Column("cause_ref")]
    [MaxLength(AssetMovement.MAX_CAUSE_REF_LENGTH)]
    public string? CauseRef { get; set; }

    [Column("actor")]
    public int Actor { get; set; }

    /// <summary>The seq of the charge's first movement; a refund's movements count from it too.</summary>
    [Column("first_seq")]
    public short FirstSeq { get; set; }

    /// <summary>What was taken, one entry per currency, as JSON.</summary>
    [Column("price", TypeName = "text")]
    public string Price { get; set; } = "[]";

    /// <summary>What it pays for, part by part, as JSON; null when it is one thing.</summary>
    [Column("owed", TypeName = "text")]
    public string? Owed { get; set; }

    /// <summary>
    /// How many parts have been handed over. Every write to the row names the count it expects,
    /// so a part is handed over once and a charge some of which was handed over is not refunded.
    /// </summary>
    [Column("handed_over")]
    [ConcurrencyCheck]
    public int HandedOver { get; set; }

    /// <summary>UTC.</summary>
    [Column("created_at")]
    public DateTime CreatedAt { get; set; }

    /// <summary>UTC: when the purchase, or the last attempt to settle it, began.</summary>
    [Column("attempted_at")]
    public DateTime AttemptedAt { get; set; }

    [ForeignKey(nameof(PlayerEntityId))]
    public PlayerEntity? PlayerEntity { get; set; }
}
