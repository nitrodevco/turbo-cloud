using Orleans;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Rooms.Snapshots.Avatars;

[GenerateSerializer, Immutable]
public record RoomAvatarSnapshot
{
    [Id(0)]
    public required RoomObjectType AvatarType { get; init; }

    [Id(1)]
    public required int WebId { get; init; }

    [Id(2)]
    public required string Name { get; init; }

    [Id(3)]
    public required string Motto { get; init; }

    [Id(4)]
    public required string Figure { get; init; }

    [Id(5)]
    public required RoomObjectId ObjectId { get; init; }

    [Id(6)]
    public required int X { get; init; }

    [Id(7)]
    public required int Y { get; init; }

    [Id(8)]
    public required Altitude Z { get; init; }

    [Id(9)]
    public required Rotation BodyRotation { get; init; }

    [Id(10)]
    public required Rotation HeadRotation { get; init; }

    [Id(11)]
    public required int JumpPower { get; init; }

    [Id(12)]
    public required string Status { get; init; }

    /// <summary>Not on the wire in the Users packet; replayed as a dance update on room entry.</summary>
    [Id(13)]
    public required AvatarDanceType DanceType { get; init; }

    /// <summary>
    /// The effect the room is shown (<c>IRoomAvatar.ShownEffectId</c>), also replayed on room
    /// entry, as an effect update. Zero is no effect.
    /// </summary>
    [Id(14)]
    public required int EffectId { get; init; }

    /// <summary>
    /// Also replayed on room entry, as a sleep update. Without it an avatar that dozed off
    /// before the player arrived is drawn awake for them until it next moves.
    /// </summary>
    [Id(15)]
    public required bool IsIdle { get; init; }
}
