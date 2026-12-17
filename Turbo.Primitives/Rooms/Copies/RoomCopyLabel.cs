namespace Turbo.Primitives.Rooms.Copies;

/// <summary>What a WIRED label furni says and how it shows it.</summary>
public sealed record RoomCopyLabel
{
    public string? Text { get; init; }
    public int Color { get; init; }
    public int Visibility { get; init; }
    public bool AlwaysOpen { get; init; }
}
