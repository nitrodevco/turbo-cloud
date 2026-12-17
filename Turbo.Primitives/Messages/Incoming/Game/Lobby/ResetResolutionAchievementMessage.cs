using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Messages.Incoming.Game.Lobby;

public record ResetResolutionAchievementMessage : IMessageEvent
{
    public required RoomObjectId ObjectId { get; init; }
}
