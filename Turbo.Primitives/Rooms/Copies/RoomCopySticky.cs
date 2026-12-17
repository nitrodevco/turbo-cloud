namespace Turbo.Primitives.Rooms.Copies;

/// <summary>A post-it's colour and note.</summary>
public sealed record RoomCopySticky
{
    public string? Color { get; init; }
    public string? Text { get; init; }
}
