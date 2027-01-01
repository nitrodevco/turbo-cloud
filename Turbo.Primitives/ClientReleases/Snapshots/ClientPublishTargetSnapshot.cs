using System;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Primitives.ClientReleases.Snapshots;

/// <summary>A place the client is published to: whether it has a password, never the password.</summary>
public sealed record ClientPublishTargetSnapshot
{
    public required int Id { get; init; }

    public required string Name { get; init; }

    public required PublishProtocol Protocol { get; init; }

    public required string Host { get; init; }

    /// <summary>Zero for the protocol's own port.</summary>
    public required int Port { get; init; }

    public required string User { get; init; }

    public required bool HasPassword { get; init; }

    public required string RemotePath { get; init; }

    public required string PublicUrl { get; init; }

    public required bool AllowSelfSigned { get; init; }

    /// <summary>The Cloudflare zone purged after a publish; empty when it purges none.</summary>
    public required string CloudflareZoneId { get; init; }

    public required bool HasCloudflareToken { get; init; }

    /// <summary>SFTP: the host key fingerprint trusted, once it has connected.</summary>
    public string? HostKey { get; init; }

    /// <summary>When a client last went live there; null while none did.</summary>
    public DateTime? PublishedAt { get; init; }

    /// <summary>The revision of the packet ids the client there has.</summary>
    public string? Revision { get; init; }
}
