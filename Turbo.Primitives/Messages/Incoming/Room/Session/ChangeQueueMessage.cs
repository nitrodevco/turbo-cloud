using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Primitives.Messages.Incoming.Room.Session;

/// <summary>
/// The queue window's change button: <see cref="RoomQueueTargetType.Spectator"/> to watch the
/// room while waiting, <see cref="RoomQueueTargetType.Visitor"/> when pressed while watching
/// (<c>RoomQueueWidget.changeQueue</c>). The window closes and comes back only with the next
/// <c>RoomQueueStatus</c>.
/// </summary>
public record ChangeQueueMessage : IMessageEvent
{
    public required RoomQueueTargetType Target { get; init; }
}
