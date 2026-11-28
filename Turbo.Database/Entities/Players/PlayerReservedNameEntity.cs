using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Turbo.Primitives.Players;

namespace Turbo.Database.Entities.Players;

/// <summary>
/// A name a player gave up in a paid name change (client build 116) and keeps for themselves: no
/// other player can take it, and its holder can change back to it or release it. Its key is
/// unique, as a player's own name's is, and no name a player has is anyone's reserved one.
/// </summary>
[Table("player_reserved_names")]
[Index(nameof(NameKey), IsUnique = true)]
[Index(nameof(PlayerEntityId))]
public class PlayerReservedNameEntity : TurboEntity
{
    private string _name = string.Empty;

    [Column("player_id")]
    public required int PlayerEntityId { get; set; }

    /// <summary>The name as it was written; setting it sets <see cref="NameKey"/>.</summary>
    [Column("name")]
    public required string Name
    {
        get => _name;
        set
        {
            _name = value;
            NameKey = PlayerNames.Key(value);
        }
    }

    /// <summary><see cref="PlayerNames.Key"/> of the name, as <c>players.name_key</c> is.</summary>
    [Column("name_key")]
    public string NameKey { get; private set; } = string.Empty;

    [ForeignKey(nameof(PlayerEntityId))]
    public PlayerEntity? PlayerEntity { get; set; }
}
