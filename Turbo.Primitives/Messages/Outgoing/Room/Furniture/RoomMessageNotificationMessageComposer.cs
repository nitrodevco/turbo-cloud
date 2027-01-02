using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms;

namespace Turbo.Primitives.Messages.Outgoing.Room.Furniture;

/// <summary>
/// "N messages were posted in this room": a bubble leading to the room, which the client draws only
/// while the hotel has the text <c>notifications.text.room.messages.posted</c>.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record RoomMessageNotificationMessageComposer : IComposer
{
    [Id(0)]
    public required RoomId RoomId { get; init; }

    [Id(1)]
    public required string RoomName { get; init; }

    [Id(2)]
    public required int MessageCount { get; init; }
}
