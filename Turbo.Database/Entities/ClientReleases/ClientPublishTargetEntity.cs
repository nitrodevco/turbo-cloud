using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Turbo.Database.Entities.Assets;
using Turbo.Database.Entities.Protocol;

namespace Turbo.Database.Entities.ClientReleases;

/// <summary>Where the client is published: the root of the site players load it from.</summary>
[Table("client_publish_targets")]
public class ClientPublishTargetEntity : PublishTargetEntity
{
    /// <summary>When a client last went live there; null while none did.</summary>
    [Column("published_at")]
    public DateTime? PublishedAt { get; set; }

    /// <summary>
    /// The revision of the packet ids the client there has. Null while none is there, and while one
    /// is being switched: a server that stopped then can't know which the page names.
    /// </summary>
    [Column("revision")]
    [MaxLength(PacketManifestEntity.REVISION_MAX_LENGTH)]
    public string? Revision { get; set; }

    public IList<ClientPublishedFileEntity>? Files { get; set; }
}
