using Orleans;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Primitives.Inventory.Snapshots;

/// <summary>
/// A room where some of a player's own furniture stands, as the inventory's By Room tab lists it
/// (client build 116): the room as the navigator knows it, and how many of the player's items
/// stand in it.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record FurnitureRoomSnapshot
{
    [Id(0)]
    public required RoomId RoomId { get; init; }

    [Id(1)]
    public required string RoomName { get; init; }

    /// <summary>Empty for a room that hides its owner, unless the player is the owner.</summary>
    [Id(2)]
    public required string OwnerName { get; init; }

    [Id(3)]
    public required RoomDoorModeType DoorMode { get; init; }

    /// <summary>How many of the player's items stand in the room.</summary>
    [Id(4)]
    public required int FurnitureCount { get; init; }
}
