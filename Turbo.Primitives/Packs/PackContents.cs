using System.Collections.Immutable;

namespace Turbo.Primitives.Packs;

/// <summary>
/// A pack as it is before it is installed: its manifest, the names of the sections its
/// <c>content/</c> brings, whether this server has them or not, and what installing those it has
/// needs. Whoever installs it decides by this whether the staff member may.
/// </summary>
public sealed record PackContents(
    PackManifest Manifest,
    ImmutableArray<string> Sections,
    ImmutableArray<ContentNeed> Needs
);
