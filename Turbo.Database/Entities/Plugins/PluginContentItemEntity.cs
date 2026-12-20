using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Gamedata;
using Turbo.Primitives.Plugins.Enums;

namespace Turbo.Database.Entities.Plugins;

/// <summary>
/// One item of a plugin's <c>content/</c> folder and what the hotel did with it: the ledger a
/// later install, update or uninstall of the plugin reads (<c>docs/packs.md</c>, "The ledger").
/// The item's own value is not kept: it is in the plugin's folder, and the row it became is the
/// hotel's.
/// </summary>
[Table("plugin_content_items")]
[Index(nameof(PluginKey), nameof(Section), nameof(ItemKey), IsUnique = true)]
public class PluginContentItemEntity : TurboEntity
{
    public const int SECTION_MAX_LENGTH = 64;
    public const int ITEM_KEY_MAX_LENGTH = 255;
    public const int TARGET_ID_MAX_LENGTH = 64;
    public const int HASH_LENGTH = 64;

    [Column("plugin_key")]
    [MaxLength(GamedataPluginValueEntity.PLUGIN_KEY_MAX_LENGTH)]
    public required string PluginKey { get; set; }

    /// <summary>The section's name, as its file in the pack is called.</summary>
    [Column("section")]
    [MaxLength(SECTION_MAX_LENGTH)]
    public required string Section { get; set; }

    /// <summary>The item's key in its section, exactly as the pack writes it.</summary>
    [Column("item_key")]
    [MaxLength(ITEM_KEY_MAX_LENGTH)]
    public required string ItemKey { get; set; }

    [Column("state")]
    public required PluginContentState State { get; set; }

    /// <summary>
    /// The SHA-256 of the value the plugin last gave the row, or found it equal to: while the
    /// hotel's row still has it, the row is as the plugin left it. Null for an item that became no row.
    /// </summary>
    [Column("given_hash")]
    [MaxLength(HASH_LENGTH)]
    public string? GivenHash { get; set; }

    /// <summary>The id of the hotel's row, as its section names rows; null for an item that became none.</summary>
    [Column("target_id")]
    [MaxLength(TARGET_ID_MAX_LENGTH)]
    public string? TargetId { get; set; }

    /// <summary>What a <see cref="PluginContentState.Waiting"/> item names that the hotel lacks.</summary>
    [Column("missing")]
    public List<string>? Missing { get; set; }

    /// <summary>Why the item was refused, in the editor's words.</summary>
    [Column("reason", TypeName = "text")]
    public string? Reason { get; set; }
}
