using Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Furniture.Interactions;

/// <summary>
/// Where a hopper sends the player hopping in it: the answer of <c>IHopperDestinationGrain</c>,
/// told to the hopper through <c>IRoomGrain.InteractWithItemRemotelyAsync</c>, never by a
/// client. The hopper takes it only while it is still looking for a room for that player.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record HopperDestinationInteraction : FurnitureInteraction
{
    /// <summary>The player the room was looked for.</summary>
    [Id(0)]
    public required PlayerId PlayerId { get; init; }

    /// <summary>The room to send them to; null when no room would let them in.</summary>
    [Id(1)]
    public RoomId? RoomId { get; init; }

    /// <summary>The hopper of the same kind in that room that they arrive in.</summary>
    [Id(2)]
    public RoomObjectId ItemId { get; init; }
}
