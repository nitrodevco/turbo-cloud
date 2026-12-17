namespace Turbo.Primitives.Rooms.Copies;

/// <summary>The value of a variable on a furni, or the room's own (<see cref="Furni"/> null).</summary>
public sealed record RoomCopyVariableValue
{
    public long? Furni { get; init; }
    public long Value { get; init; }
}
