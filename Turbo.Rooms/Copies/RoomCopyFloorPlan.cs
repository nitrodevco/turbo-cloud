using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Rooms.Copies;

/// <summary>A copy's floor plan, checked: its rows as a model row stores them, and a door on an open tile.</summary>
internal sealed record RoomCopyFloorPlan(
    string Model,
    int Width,
    int Length,
    int DoorX,
    int DoorY,
    Rotation DoorRotation
)
{
    public bool Holds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Length;
}
