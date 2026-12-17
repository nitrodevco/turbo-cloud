namespace Turbo.Primitives.Rooms.Copies;

/// <summary>The part of a room's settings only its owner is sent.</summary>
public sealed record RoomCopySettings
{
    public bool AllowPetsEat { get; init; }
    public bool AllowWalkThrough { get; init; }
    public bool LeaveOnDoorTile { get; init; }
    public bool IdleSleep { get; init; }
    public int IdleSleepSeconds { get; init; }
    public bool IdleKick { get; init; }
    public int IdleKickSeconds { get; init; }
    public bool MuteAllPets { get; init; }
}
