namespace Turbo.Primitives.Rooms.Copies;

/// <summary>A bot where it stood.</summary>
public sealed record RoomCopyBot
{
    public string? Name { get; init; }
    public string? Motto { get; init; }
    public string? Figure { get; init; }
    public string? Gender { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public double Z { get; init; }
    public int Rotation { get; init; }
    public int Dance { get; init; }

    /// <summary>Its chat setup as its editor was sent it, or null when the script could not read it.</summary>
    public string? Chat { get; init; }
}
