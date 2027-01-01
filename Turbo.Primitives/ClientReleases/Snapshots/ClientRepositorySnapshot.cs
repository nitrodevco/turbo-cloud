using System;

namespace Turbo.Primitives.ClientReleases.Snapshots;

/// <summary>The repository the client is built from: whether it has an access token, never the token.</summary>
public sealed record ClientRepositorySnapshot
{
    public required string Url { get; init; }

    public required string Branch { get; init; }

    /// <summary>The user name sent with the token; empty for the one most hosts take.</summary>
    public required string User { get; init; }

    public required bool HasToken { get; init; }

    /// <summary>The commit the branch was at when it was last read; null until it was.</summary>
    public string? HeadCommit { get; init; }

    /// <summary>When the repository was last asked; null while this server has not.</summary>
    public DateTime? CheckedAtUtc { get; init; }

    /// <summary>Why it could not be read then, in words; null when it could.</summary>
    public string? Error { get; init; }
}
