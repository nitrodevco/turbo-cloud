using System.Collections.Generic;

namespace Turbo.Gamedata.ClientReleases.Building;

/// <summary>A repository's branches, each with the commit it is at, and its default one.</summary>
internal sealed record GitBranches(IReadOnlyDictionary<string, string> Commits, string? Default);
