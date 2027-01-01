using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Turbo.Database.Entities.ClientReleases;

/// <summary>
/// A file of the client a target was sent. Only these are ever deleted there, and only some time
/// after the client stopped using them: a page already open still loads parts of its own build.
/// </summary>
[Table("client_published_files")]
[Index(nameof(TargetEntityId), nameof(Path), IsUnique = true)]
public class ClientPublishedFileEntity : TurboEntity
{
    public const int PATH_MAX_LENGTH = 255;

    [Column("target_id")]
    public required int TargetEntityId { get; set; }

    /// <summary>Its path under the target's folder: <c>assets/index-4f1c.js</c>.</summary>
    [Column("path")]
    [MaxLength(PATH_MAX_LENGTH)]
    public required string Path { get; set; }

    [Column("hash")]
    [MaxLength(40)]
    public required string Hash { get; set; }

    /// <summary>Since when the client there has not used it; null for one it uses.</summary>
    [Column("unused_since")]
    public DateTime? UnusedSince { get; set; }

    [ForeignKey(nameof(TargetEntityId))]
    public ClientPublishTargetEntity? Target { get; set; }
}
