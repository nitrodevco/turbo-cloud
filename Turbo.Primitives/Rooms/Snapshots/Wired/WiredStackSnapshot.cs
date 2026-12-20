using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Rooms.Snapshots.Wired;

/// <summary>
/// One wired stack of a room: the boxes on one tile, or on one virtual stack. A tile's
/// <see cref="StackId"/> is its index and it has an <see cref="X"/> and <see cref="Y"/>; a virtual
/// stack's is negative and it is nowhere.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record WiredStackSnapshot
{
    [Id(0)]
    public required int StackId { get; init; }

    [Id(1)]
    public required bool IsVirtual { get; init; }

    [Id(2)]
    public required int X { get; init; }

    [Id(3)]
    public required int Y { get; init; }

    [Id(4)]
    public required ImmutableArray<WiredStackItemSnapshot> Items { get; init; }
}
