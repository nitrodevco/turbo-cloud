using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Players;

namespace Turbo.Database.Entities.Admin;

/// <summary>
/// A link that lets a player make the passkey they sign in to the admin panel with, kept so one
/// made by another program than the server (<c>Turbo.Main setup</c>) or before a restart still works.
/// Holds the hash of the link's token, never the token: a copy of the table signs nobody in. The
/// row goes when the link is used.
/// </summary>
[Table("admin_setup_links")]
[Index(nameof(TokenHash), IsUnique = true)]
[Index(nameof(PlayerEntityId))]
public class AdminSetupLinkEntity : TurboEntity
{
    /// <summary>
    /// Whose passkey it makes. Null for the link of the hotel's owner, which is nobody's until they
    /// have picked their username on it.
    /// </summary>
    [Column("player_id")]
    public int? PlayerEntityId { get; set; }

    /// <summary>SHA-256 of the link's token, upper-case hex.</summary>
    [Column("token_hash")]
    [MaxLength(64)]
    public required string TokenHash { get; set; }

    [Column("expires_at")]
    public DateTime ExpiresAt { get; set; }

    [ForeignKey(nameof(PlayerEntityId))]
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public PlayerEntity? PlayerEntity { get; set; }
}
