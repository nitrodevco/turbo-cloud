using Orleans;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Furniture.Interactions;

/// <summary>
/// A teleporter is told that the half it leads to was paired with another: it lets go, so that
/// it leads nowhere rather than to a teleporter that no longer leads back. Sent by the room the
/// relinked half stands in (<see cref="RelinkTeleportInteraction"/>) to a former partner
/// standing in another room, never by a client; a half that names another item by now is left
/// as it is.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record ReleaseTeleportLinkInteraction : FurnitureInteraction
{
    /// <summary>The half that was paired anew, which the teleporter must still name to let go.</summary>
    [Id(0)]
    public required RoomObjectId FormerPartnerId { get; init; }
}
