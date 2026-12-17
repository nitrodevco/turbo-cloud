namespace Turbo.Primitives.Rooms.Copies;

/// <summary>One of a moodlight's presets.</summary>
public sealed record RoomCopyDimmerPreset
{
    public int Id { get; init; }
    public int Type { get; init; }
    public string? Color { get; init; }
    public int Brightness { get; init; }
    public bool KeepFurniLights { get; init; }
}
