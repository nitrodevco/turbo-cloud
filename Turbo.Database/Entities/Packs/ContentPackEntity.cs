using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Turbo.Primitives.Packs;

namespace Turbo.Database.Entities.Packs;

/// <summary>
/// A content pack the hotel has (<c>docs/packs.md</c>), as its <c>pack.json</c> says it. Its
/// files are kept by the server, its latest version only; what it gave the hotel is in
/// <see cref="ContentPackItemEntity"/>.
/// </summary>
[Table("content_packs")]
[Index(nameof(PackKey), IsUnique = true)]
public class ContentPackEntity : TurboEntity
{
    public const int ROOM_OWNER_MAX_LENGTH = 64;

    [Column("pack_key")]
    [MaxLength(PackManifest.KEY_MAX_LENGTH)]
    public required string PackKey { get; set; }

    [Column("name")]
    [MaxLength(PackManifest.NAME_MAX_LENGTH)]
    public required string Name { get; set; }

    /// <summary>The version whose files the server keeps.</summary>
    [Column("version")]
    [MaxLength(PackManifest.VERSION_MAX_LENGTH)]
    public required string Version { get; set; }

    [Column("author")]
    [MaxLength(PackManifest.AUTHOR_MAX_LENGTH)]
    public required string Author { get; set; }

    /// <summary>
    /// The version whose install last came to its end; another than <see cref="Version"/>, or
    /// null, when a section of it failed.
    /// </summary>
    [Column("installed_version")]
    [MaxLength(PackManifest.VERSION_MAX_LENGTH)]
    public string? InstalledVersion { get; set; }

    /// <summary>When staff last installed it, whatever came of it.</summary>
    [Column("installed_at")]
    public DateTime InstalledAt { get; set; }

    /// <summary>
    /// The player the pack's rooms are built for, by name, once staff named one; null builds
    /// them for the hotel's owner. Kept so a room that waited for its furni, or one a later
    /// version adds, becomes the same player's.
    /// </summary>
    [Column("room_owner")]
    [MaxLength(ROOM_OWNER_MAX_LENGTH)]
    public string? RoomOwner { get; set; }
}
