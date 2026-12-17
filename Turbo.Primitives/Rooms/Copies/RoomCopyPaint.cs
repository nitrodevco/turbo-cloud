namespace Turbo.Primitives.Rooms.Copies;

/// <summary>The room's paint, each null when it was never painted.</summary>
public sealed record RoomCopyPaint
{
    public string? Floor { get; init; }
    public string? Wallpaper { get; init; }
    public string? Landscape { get; init; }
}
