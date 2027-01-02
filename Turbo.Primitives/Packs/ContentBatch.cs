using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Turbo.Primitives.Packs;

/// <summary>
/// What one install writes to a section, in the pack's order, who writes it and how staff asked
/// for the pack to be installed (<see cref="Options"/>: whose its rooms become). On a
/// <see cref="DryRun"/> everything that can be checked without saving is, and nothing is saved.
/// </summary>
public sealed record ContentBatch(
    ImmutableArray<ContentWrite> Items,
    ContentActor Actor,
    bool DryRun,
    PackInstallOptions Options
)
{
    /// <summary>
    /// The pack's <c>content/</c> folder, where a section whose items come with files (a chat
    /// style's bitmaps) reads them as it writes. An item's value holds only what tells one
    /// file from another, never the file.
    /// </summary>
    public string Folder { get; init; } = string.Empty;

    /// <summary>
    /// The items of the pack's other sections, by section, for which the hotel kept a row of its
    /// own that differs. What names such an item by its key finds the hotel's, so a section
    /// whose items only fit the pack's (the parts of a clothing bundle) refuses them.
    /// </summary>
    public IReadOnlyDictionary<string, HashSet<string>> HotelsOwn { get; init; } =
        ImmutableDictionary<string, HashSet<string>>.Empty;

    /// <summary>Whether the hotel kept a row of its own for an item of another section (<see cref="HotelsOwn"/>), whatever the case its key is written in.</summary>
    public bool IsHotelsOwn(string section, string key) =>
        HotelsOwn.TryGetValue(section, out var kept)
        && kept.Contains(key, StringComparer.OrdinalIgnoreCase);
}
