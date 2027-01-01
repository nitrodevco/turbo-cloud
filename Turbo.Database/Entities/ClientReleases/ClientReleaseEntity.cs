using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Turbo.Database.Entities.Protocol;
using Turbo.Primitives.ClientReleases.Enums;

namespace Turbo.Database.Entities.ClientReleases;

/// <summary>
/// A build of the client that was published, or waits to be. While it is live or waits, its files
/// are a zip in the release folder, named by this row's id, with no hotel's packet ids in them:
/// those are written in as it is published.
/// </summary>
[Table("client_releases")]
public class ClientReleaseEntity : TurboEntity
{
    public const int BUILD_MAX_LENGTH = 128;
    public const int COMMIT_TITLE_MAX_LENGTH = 200;

    /// <summary>The build's own name, as the client's page has it.</summary>
    [Column("build")]
    [MaxLength(BUILD_MAX_LENGTH)]
    public required string Build { get; set; }

    [Column("source")]
    public required ClientReleaseSource Source { get; set; }

    /// <summary>The zip's size in bytes.</summary>
    [Column("size")]
    public required long Size { get; set; }

    /// <summary>Who had it built; zero for one a build sent or a push made.</summary>
    [Column("player_id")]
    public required int PlayerId { get; set; }

    /// <summary>The branch the server built it from; null for one built elsewhere.</summary>
    [Column("branch")]
    [MaxLength(ClientRepositoryEntity.BRANCH_MAX_LENGTH)]
    public string? Branch { get; set; }

    /// <summary>The first line of its commit's message, when the server built it.</summary>
    [Column("commit_title")]
    [MaxLength(COMMIT_TITLE_MAX_LENGTH)]
    public string? CommitTitle { get; set; }

    /// <summary>Whether it is the one players load. At most one is.</summary>
    [Column("live")]
    public bool Live { get; set; }

    /// <summary>When it last went live; null while it never did.</summary>
    [Column("published_at")]
    public DateTime? PublishedAt { get; set; }

    /// <summary>The revision of the packet ids it was last published with.</summary>
    [Column("revision")]
    [MaxLength(PacketManifestEntity.REVISION_MAX_LENGTH)]
    public string? Revision { get; set; }

    /// <summary>Whether it was last published with the hotel's public key, and so encrypts.</summary>
    [Column("encrypted")]
    public bool Encrypted { get; set; }
}
