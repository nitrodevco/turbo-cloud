using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots.Avatars;

namespace Turbo.Primitives.Messages.Outgoing.Room.Engine;

[GenerateSerializer, Immutable]
public sealed record UserChangeMessageComposer : IComposer
{
    [Id(0)]
    public required RoomObjectId ObjectId { get; init; }

    [Id(1)]
    public required string Figure { get; init; }

    [Id(2)]
    public required AvatarGenderType Gender { get; init; }

    [Id(3)]
    public required string CustomInfo { get; init; }

    [Id(4)]
    public required int AchievementScore { get; init; }

    [Id(5)]
    public required int BadgesRank { get; init; }

    /// <summary>
    /// What the user wears that is a collectible, between the achievement score and the badges
    /// rank for every client; a bot wears none.
    /// </summary>
    [Id(6)]
    public AvatarCollectiblesSnapshot Collectibles { get; init; } = AvatarCollectiblesSnapshot.NONE;
}
