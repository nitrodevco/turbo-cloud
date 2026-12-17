using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>
/// An element both copies of a window have and its properties that differ, children aside.
/// <see cref="Element"/> is its name; one without a name goes by the nearest named element above
/// it and its tag (<c>header/bitmap</c>).
/// </summary>
[GenerateSerializer, Immutable]
public sealed record AssetElementDiff(
    [property: Id(0)] string Element,
    [property: Id(1)] ImmutableArray<AssetPropertyEdit> Edits
);
