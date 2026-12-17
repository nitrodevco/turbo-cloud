using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Achievements.Snapshots;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Messages.Outgoing.Game.Lobby;

/// <summary>What a resolution furni offers: the client opens its picker, the first one picked.</summary>
[GenerateSerializer, Immutable]
public sealed record AchievementResolutionsMessageComposer : IComposer
{
    [Id(0)]
    public required RoomObjectId ObjectId { get; init; }

    [Id(1)]
    public required ImmutableArray<ResolutionChoiceSnapshot> Achievements { get; init; }

    [Id(2)]
    public required int SecondsLeft { get; init; }
}
