using System.Collections.Immutable;

namespace Turbo.Primitives.ClientReleases.Snapshots;

/// <summary>A repository's branches by name, and the one it gives who asks for none.</summary>
public sealed record ClientBranchesSnapshot(ImmutableArray<string> Branches, string? Default);
