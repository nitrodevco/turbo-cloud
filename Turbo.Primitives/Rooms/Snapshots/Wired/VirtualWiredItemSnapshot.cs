using Orleans;

namespace Turbo.Primitives.Rooms.Snapshots.Wired;

/// <summary>
/// A virtual wired item as its room keeps it: a wired box, antenna or Link that stands on a
/// virtual stack instead of a tile. The stack id is negative; the item id is in the virtual band.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record VirtualWiredItemSnapshot
{
    [Id(0)]
    public required int ItemId { get; init; }

    [Id(1)]
    public required int StackId { get; init; }

    /// <summary>Its place in the stack, lowest first.</summary>
    [Id(2)]
    public required int Position { get; init; }

    [Id(3)]
    public required int DefinitionId { get; init; }

    [Id(4)]
    public required int OwnerId { get; init; }

    [Id(5)]
    public required string? ExtraData { get; init; }
}
