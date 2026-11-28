using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms;

namespace Turbo.Primitives.Messages.Incoming.Inventory.Furni;

/// <summary>
/// "Pick up furni from here" on the inventory's By Room tab (client build 116): everything the
/// player owns standing in the room goes back to their inventory, wherever the player is.
/// </summary>
public record PickUpAllItemsFromRoomMessage : IMessageEvent
{
    public required RoomId RoomId { get; init; }
}
