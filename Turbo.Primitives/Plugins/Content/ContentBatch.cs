using System.Collections.Immutable;

namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// What one install writes to a section, in the pack's order, and who writes it. On a
/// <see cref="DryRun"/> everything that can be checked without saving is, and nothing is saved.
/// </summary>
public sealed record ContentBatch(
    ImmutableArray<ContentWrite> Items,
    ContentActor Actor,
    bool DryRun
);
