using System;
using Orleans;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Inventory.Snapshots;

[GenerateSerializer, Immutable]
public sealed record FurnitureItemSnapshot
{
    [Id(0)]
    public required RoomObjectId ItemId { get; init; }

    // 1 was the sprite id; the client is sent the definition's id.

    [Id(2)]
    public required PlayerId OwnerId { get; init; }

    [Id(3)]
    public required string OwnerName { get; init; }

    [Id(4)]
    public required FurnitureDefinitionSnapshot Definition { get; init; }

    [Id(5)]
    public required StuffDataSnapshot StuffData { get; init; }

    [Id(6)]
    public required string ExtraData { get; init; }

    [Id(7)]
    public required int SecondsToExpiration { get; init; }

    [Id(8)]
    public required bool HasRentPeriodStarted { get; init; }

    /// <summary>
    /// Whether the item is rented rather than owned: a rental carries its expiry, an owned item
    /// -1. Flash's <c>FurniData</c> reads it the same way (<c>secondsToExpiration &gt; -1</c>).
    /// </summary>
    public bool IsRented => SecondsToExpiration > -1;

    [Id(9)]
    public required RoomId RoomId { get; init; }

    [Id(10)]
    public string SlotId { get; init; } = string.Empty;

    [Id(11)]
    public int Extra { get; init; } = 0;

    /// <summary>When the row was created; shown by the trade window. Null when not loaded.</summary>
    [Id(12)]
    public DateTime? CreatedAtUtc { get; init; }
}
