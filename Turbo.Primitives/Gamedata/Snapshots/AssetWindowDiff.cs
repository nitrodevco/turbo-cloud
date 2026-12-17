using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>
/// A window template (<c>templates.json</c>, keyed <c>&lt;library&gt;/&lt;asset&gt;</c>) that differs
/// from the older copy to the newer. For a changed one: its elements added and removed (named as
/// <see cref="AssetElementDiff.Element"/> is), those changed with the properties that did, the
/// window's own properties that did (<see cref="Edits"/>: its size), and the text keys its elements
/// use (<c>${catalog.title}</c>) added and removed. A changed window with none of these has the same
/// elements in another order, or inside others.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record AssetWindowDiff(
    [property: Id(0)] string Id,
    [property: Id(1)] AssetDiffChange Change,
    [property: Id(2)] ImmutableArray<string> ElementsAdded,
    [property: Id(3)] ImmutableArray<string> ElementsRemoved,
    [property: Id(5)] ImmutableArray<string> TextKeysAdded,
    [property: Id(6)] ImmutableArray<string> TextKeysRemoved,
    [property: Id(7)] ImmutableArray<AssetElementDiff> ElementsChanged,
    [property: Id(8)] ImmutableArray<AssetPropertyEdit> Edits
);
