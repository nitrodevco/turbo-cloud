using System;
using Orleans;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots.Avatars;

namespace Turbo.Primitives.Players.Snapshots;

[GenerateSerializer, Immutable]
public sealed record PlayerSummarySnapshot
{
    [Id(0)]
    public required PlayerId PlayerId { get; init; }

    [Id(1)]
    public required string Name { get; init; }

    [Id(2)]
    public required string Motto { get; init; }

    [Id(3)]
    public required string Figure { get; init; }

    [Id(4)]
    public required AvatarGenderType Gender { get; init; }

    [Id(5)]
    public required int AchievementScore { get; init; }

    [Id(6)]
    public required int BadgesRank { get; init; }

    [Id(7)]
    public required bool IsOnline { get; init; }

    [Id(8)]
    public required DateTime CreatedAt { get; init; }

    [Id(9)]
    public required DateTime LastUpdated { get; init; }

    [Id(10)]
    public required int RespectPoints { get; init; }

    [Id(11)]
    public required int RespectsLeft { get; init; }

    [Id(12)]
    public required int PetRespectsLeft { get; init; }

    [Id(13)]
    public required int RespectReplenishesLeft { get; init; }

    /// <summary>
    /// The level the profile shows (<c>ExtendedProfile.accountLevel</c>), which wired reads as
    /// <c>@level</c>.
    /// </summary>
    [Id(14)]
    public int AccountLevel { get; init; } = PlayerAccountLevel.DEFAULT;

    /// <summary>
    /// The collectibles in <see cref="Figure"/>: the numbered clothing the player wears, which
    /// the room's user packets carry (<c>docs/client-features.md</c>, <c>avatar_collectibles</c>).
    /// </summary>
    [Id(15)]
    public AvatarCollectiblesSnapshot Collectibles { get; init; } = AvatarCollectiblesSnapshot.NONE;
}
