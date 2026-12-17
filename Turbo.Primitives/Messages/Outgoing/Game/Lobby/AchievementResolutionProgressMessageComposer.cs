using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Messages.Outgoing.Game.Lobby;

/// <summary>How far the resolution a furni runs is: the client opens its progress window on it.</summary>
[GenerateSerializer, Immutable]
public sealed record AchievementResolutionProgressMessageComposer : IComposer
{
    [Id(0)]
    public required RoomObjectId ObjectId { get; init; }

    [Id(1)]
    public required int AchievementId { get; init; }

    /// <summary>The badge of the level to reach.</summary>
    [Id(2)]
    public required string BadgeCode { get; init; }

    [Id(3)]
    public required int Progress { get; init; }

    [Id(4)]
    public required int Total { get; init; }

    [Id(5)]
    public required int SecondsLeft { get; init; }
}
