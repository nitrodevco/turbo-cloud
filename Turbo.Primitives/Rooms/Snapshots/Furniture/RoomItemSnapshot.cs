using Orleans;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Rooms.Snapshots.Furniture;

[GenerateSerializer, Immutable]
public abstract record RoomItemSnapshot
{
    [Id(0)]
    public required RoomObjectId ObjectId { get; init; }

    [Id(1)]
    public required PlayerId OwnerId { get; init; }

    [Id(2)]
    public required string OwnerName { get; init; }

    /// <summary>The furni's definition, which is the type the client is sent for it.</summary>
    [Id(3)]
    public required int DefinitionId { get; init; }

    // 4 was the sprite id, which the definition's id replaced.

    [Id(5)]
    public required int X { get; init; }

    [Id(6)]
    public required int Y { get; init; }

    [Id(7)]
    public required Altitude Z { get; init; }

    [Id(8)]
    public required Rotation Rotation { get; init; }

    [Id(9)]
    public required Altitude StackHeight { get; init; }

    [Id(10)]
    public required StuffDataSnapshot StuffData { get; init; }

    [Id(11)]
    public required string ExtraData { get; init; }

    [Id(12)]
    public required FurnitureUsageType UsagePolicy { get; init; }
}
