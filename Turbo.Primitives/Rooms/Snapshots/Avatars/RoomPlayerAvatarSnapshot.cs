using Orleans;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Primitives.Rooms.Snapshots.Avatars;

[GenerateSerializer, Immutable]
public sealed record RoomPlayerAvatarSnapshot : RoomAvatarSnapshot
{
    [Id(12)]
    public required AvatarGenderType Gender { get; init; }

    [Id(15)]
    public required int GroupId { get; init; }

    [Id(16)]
    public required WornGuildStatus GroupStatus { get; init; }

    [Id(17)]
    public required string GroupName { get; init; }

    [Id(18)]
    public required string SwimFigure { get; init; }

    [Id(19)]
    public required int ActivityPoints { get; init; }

    [Id(20)]
    public required bool IsModerator { get; init; }

    [Id(21)]
    public required int BadgesRank { get; init; }

    /// <summary>What the user wears that is a collectible; <see cref="AvatarCollectiblesSnapshot.NONE"/> when nothing.</summary>
    [Id(22)]
    public AvatarCollectiblesSnapshot Collectibles { get; init; } = AvatarCollectiblesSnapshot.NONE;

    /// <summary>What the user is to the group whose homeroom the room is.</summary>
    [Id(23)]
    public RoomGuildStandingType HomeroomStanding { get; init; }
}
