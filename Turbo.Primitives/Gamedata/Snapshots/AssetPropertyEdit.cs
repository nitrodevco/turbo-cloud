using Orleans;

namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>
/// One property of a window or of an element in it that differs, with its value in the older copy
/// and the newer (text as it is, anything else as its JSON); null where that copy has none. A
/// property of a property is named with it: <c>params.scale</c>, <c>vars.asset_uri</c>.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record AssetPropertyEdit(
    [property: Id(0)] string Property,
    [property: Id(1)] string? Before,
    [property: Id(2)] string? After
);
