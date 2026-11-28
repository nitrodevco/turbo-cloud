using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms;

namespace Turbo.Primitives.Messages.Outgoing.Inventory.Furni;

/// <summary>
/// The answer to <c>PickUpAllItemsFromRoom</c> (client build 116). On success the client asks for
/// its By Room list again; on failure, or with no answer within 15 seconds, it shows an error.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record PickUpAllItemsFromRoomResultEventMessageComposer : IComposer
{
    [Id(0)]
    public required RoomId RoomId { get; init; }

    [Id(1)]
    public required bool Success { get; init; }
}
