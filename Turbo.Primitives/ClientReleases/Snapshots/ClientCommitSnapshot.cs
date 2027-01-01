using System;

namespace Turbo.Primitives.ClientReleases.Snapshots;

/// <summary>A commit of the client's repository: its whole hash and the first line of its message.</summary>
public sealed record ClientCommitSnapshot(string Hash, string Title, DateTime CommittedAtUtc);
