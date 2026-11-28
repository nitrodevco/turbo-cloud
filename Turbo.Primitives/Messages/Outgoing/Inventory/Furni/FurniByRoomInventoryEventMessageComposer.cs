using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Inventory.Furni;

/// <summary>
/// The inventory's By Room tab (client build 116, the answer to <c>RequestFurniByRoom</c>): the
/// rooms where the player's own furniture stands. The client sorts them by count itself.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record FurniByRoomInventoryEventMessageComposer : IComposer
{
    [Id(0)]
    public required ImmutableArray<FurnitureRoomSnapshot> Rooms { get; init; }
}
