using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Players;

namespace Turbo.Database.Entities.Guilds;

/// <summary>
/// An open invitation of one player to one group. The row goes when it is answered, taken back or
/// pointless (the player is in the group by then, or blocked from it), so every row is open.
/// </summary>
[Table("guild_invitations")]
[Index(nameof(GuildEntityId), nameof(PlayerEntityId), IsUnique = true)]
// The player's own list and count, which the unique index above (guild first) cannot serve.
[Index(nameof(PlayerEntityId))]
public class GuildInvitationEntity : TurboEntity
{
    [Column("guild_id")]
    public required int GuildEntityId { get; set; }

    /// <summary>The player invited.</summary>
    [Column("player_id")]
    public required int PlayerEntityId { get; set; }

    /// <summary>
    /// Who invited them, or null for the homeroom's wired. The client says the two apart, so an
    /// invitation goes with the account that sent it rather than turning into one by wired.
    /// </summary>
    [Column("inviter_id")]
    public int? InviterEntityId { get; set; }

    [ForeignKey(nameof(GuildEntityId))]
    public GuildEntity? GuildEntity { get; set; }

    [ForeignKey(nameof(PlayerEntityId))]
    public PlayerEntity? PlayerEntity { get; set; }

    [ForeignKey(nameof(InviterEntityId))]
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public PlayerEntity? InviterEntity { get; set; }
}
