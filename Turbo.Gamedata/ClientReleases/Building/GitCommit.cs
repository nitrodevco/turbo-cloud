using System;

namespace Turbo.Gamedata.ClientReleases.Building;

/// <summary>A commit by its hash, with when it was made and the first line of its message.</summary>
internal sealed record GitCommit(string Hash, DateTime CommittedAtUtc, string Title)
{
    /// <summary>How much of a hash names a commit, and the build made from it.</summary>
    private const int SHORT_LENGTH = 12;

    /// <summary>The commit's short name.</summary>
    public string Name => Hash.Length > SHORT_LENGTH ? Hash[..SHORT_LENGTH] : Hash;
}
