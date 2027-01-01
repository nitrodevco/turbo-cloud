using System;
using Turbo.Primitives.ClientReleases.Enums;

namespace Turbo.Primitives.ClientReleases.Snapshots;

/// <summary>A build of the client that was published, or that was sent to the hotel and waits to be.</summary>
public sealed record ClientReleaseSnapshot
{
    public required int Id { get; init; }

    /// <summary>The build's own name.</summary>
    public required string Build { get; init; }

    public required ClientReleaseSource Source { get; init; }

    /// <summary>In bytes, as it was sent.</summary>
    public required long Size { get; init; }

    /// <summary>Who had it built; zero for one a build sent or a push made.</summary>
    public required int PlayerId { get; init; }

    /// <summary>The branch the server built it from; null for one built elsewhere.</summary>
    public string? Branch { get; init; }

    /// <summary>The first line of its commit's message, when the server built it.</summary>
    public string? CommitTitle { get; init; }

    public required DateTime CreatedAt { get; init; }

    /// <summary>Whether it is the one players load.</summary>
    public required bool Live { get; init; }

    /// <summary>When it last went live; null while it never did.</summary>
    public DateTime? PublishedAt { get; init; }

    /// <summary>The revision of the packet ids it was last published with.</summary>
    public string? Revision { get; init; }

    /// <summary>Whether it was last published with the hotel's public key.</summary>
    public bool Encrypted { get; init; }

    /// <summary>Why this server can't publish it, in words; null when it can, and for one that was live before.</summary>
    public string? Problem { get; init; }
}
