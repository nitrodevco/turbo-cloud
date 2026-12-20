using Orleans;

namespace Turbo.Primitives.Rooms.Snapshots.Wired;

/// <summary>
/// How often a virtual wired item has flashed since its room loaded: a box on a tile shows that
/// by flipping its state, a virtual one has nobody to show it to but an editor that asks.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record WiredActivitySnapshot
{
    [Id(0)]
    public required int ItemId { get; init; }

    [Id(1)]
    public required int Count { get; init; }
}
