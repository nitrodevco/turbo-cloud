using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Inventory.Furni;

/// <summary>
/// The inventory's By Room tab was opened (client build 116, a client whose configuration sets
/// <c>enable_furni_by_room_fetching</c>): it asks at most once every 20 seconds.
/// </summary>
public record RequestFurniByRoomMessage : IMessageEvent { }
