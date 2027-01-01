namespace Turbo.Primitives.ClientReleases.Snapshots;

/// <summary>Where the hotel's client stands, but for its release, its targets and its repository.</summary>
public sealed record ClientReleaseStatusSnapshot
{
    /// <summary>The revision of the packet ids the server speaks.</summary>
    public required string Revision { get; init; }

    /// <summary>Whether clients are given a public key, which a shuffle then changes too.</summary>
    public required bool Encrypts { get; init; }

    /// <summary>Whether every deploy goes live with new packet ids.</summary>
    public required bool ShuffleOnRelease { get; init; }

    /// <summary>Whether a push to the repository's branch is built and deployed by itself.</summary>
    public required bool DeployOnPush { get; init; }

    /// <summary>Whether each build of the client makes its imager too.</summary>
    public required bool BuildImager { get; init; }

    /// <summary>What this server lacks to build a client, in words; null when it can.</summary>
    public required string? BuildProblem { get; init; }

    /// <summary>The job running, or the last one.</summary>
    public required ClientJobSnapshot? Job { get; init; }
}
