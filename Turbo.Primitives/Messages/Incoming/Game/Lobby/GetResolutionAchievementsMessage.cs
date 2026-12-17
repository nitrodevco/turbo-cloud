using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Messages.Incoming.Game.Lobby;

public record GetResolutionAchievementsMessage : IMessageEvent
{
    public required RoomObjectId ObjectId { get; init; }

    /// <summary>The achievement picked for it; 0 to be shown what it stands on.</summary>
    public required int AchievementId { get; init; }
}
