using Orleans;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Furniture.Interactions;

/// <summary>Pair a teleporter with another teleporter of its owner standing in the same room.</summary>
[GenerateSerializer, Immutable]
public sealed record RelinkTeleportInteraction : FurnitureInteraction
{
    [Id(0)]
    public required RoomObjectId TargetItemId { get; init; }
}
