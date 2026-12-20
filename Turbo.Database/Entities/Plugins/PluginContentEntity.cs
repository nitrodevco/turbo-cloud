using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Gamedata;

namespace Turbo.Database.Entities.Plugins;

/// <summary>
/// The version of a plugin whose <c>content/</c> the hotel last installed. A plugin on disk with
/// another version, or with no row here, has content the hotel has not taken in: content is
/// installed when staff install the plugin, never as the server starts.
/// </summary>
[Table("plugin_content")]
[Index(nameof(PluginKey), IsUnique = true)]
public class PluginContentEntity : TurboEntity
{
    public const int VERSION_MAX_LENGTH = 255;
    public const int ROOM_OWNER_MAX_LENGTH = 64;

    [Column("plugin_key")]
    [MaxLength(GamedataPluginValueEntity.PLUGIN_KEY_MAX_LENGTH)]
    public required string PluginKey { get; set; }

    [Column("version")]
    [MaxLength(VERSION_MAX_LENGTH)]
    public required string Version { get; set; }

    /// <summary>
    /// The player the plugin's rooms are built for, by name, once staff named one; null builds
    /// them for the hotel's owner. Kept so a room that waited for its furni, or one a later
    /// version adds, becomes the same player's.
    /// </summary>
    [Column("room_owner")]
    [MaxLength(ROOM_OWNER_MAX_LENGTH)]
    public string? RoomOwner { get; set; }
}
