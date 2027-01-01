using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Turbo.Primitives.Networking.Enums;

namespace Turbo.Database.Entities.Protocol;

/// <summary>
/// A packet manifest the hotel keeps: which header each packet has, as JSON, so every start
/// speaks the ids the hotel's client was built with, and the key pair that client encrypts with.
/// One row per <see cref="Slot"/>.
/// </summary>
[Table("packet_manifests")]
[Index(nameof(Slot), IsUnique = true)]
public class PacketManifestEntity : TurboEntity
{
    public const int REVISION_MAX_LENGTH = 64;

    [Column("slot")]
    public required PacketManifestSlot Slot { get; set; }

    [Column("revision")]
    [MaxLength(REVISION_MAX_LENGTH)]
    public required string Revision { get; set; }

    [Column("manifest", TypeName = "longtext")]
    public required string Manifest { get; set; }

    /// <summary>The RSA key pair (PKCS#8, as base64); null when no client was given a key with these ids.</summary>
    [Column("key_pair", TypeName = "text")]
    public string? KeyPair { get; set; }
}
