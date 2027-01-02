using System.Collections.Immutable;

namespace Turbo.Primitives.Packs;

/// <summary>The rows of one section in a new pack, those staff chose first.</summary>
public sealed record PackDraftSection(
    ContentSectionInfo Section,
    ImmutableArray<PackDraftRow> Rows
);
