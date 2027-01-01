namespace Turbo.Gamedata.ClientReleases.Building;

/// <summary>A commit staff chose, and how many of its branch's commits came after it.</summary>
internal sealed record ChosenCommit(GitCommit Commit, int Behind);
