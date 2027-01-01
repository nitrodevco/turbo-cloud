using System;

namespace Turbo.Primitives.ClientReleases.Snapshots;

/// <summary>Where the hotel's client stands, but for its releases, its targets and its repository.</summary>
public sealed record ClientReleaseStatusSnapshot
{
    /// <summary>The revision of the packet ids the server speaks.</summary>
    public required string Revision { get; init; }

    /// <summary>The revision of the shuffled ids waiting for a client; null when none wait.</summary>
    public required string? PendingRevision { get; init; }

    /// <summary>When the waiting ids are spoken, while players are being warned.</summary>
    public required DateTime? ActivatesAtUtc { get; init; }

    /// <summary>Whether clients are given a public key, which a shuffle then changes too.</summary>
    public required bool Encrypts { get; init; }

    /// <summary>Whether a deploy shuffles unless told otherwise.</summary>
    public required bool ShuffleOnRelease { get; init; }

    /// <summary>Whether a release a build sends is deployed as it arrives.</summary>
    public required bool DeployOnArrival { get; init; }

    /// <summary>Whether a push to the repository's branch is built and deployed by itself.</summary>
    public required bool DeployOnPush { get; init; }

    /// <summary>What this server lacks to build a client, in words; null when it can.</summary>
    public required string? BuildProblem { get; init; }

    /// <summary>Whether the hotel has a build hook to call.</summary>
    public required bool HookConfigured { get; init; }

    /// <summary>Whether a client build has a token to reach the hotel with.</summary>
    public required bool BuildTokenConfigured { get; init; }

    /// <summary>The job running, or the last one.</summary>
    public required ClientJobSnapshot? Job { get; init; }
}
