namespace Turbo.Primitives.Rooms.Copies;

/// <summary>A pet where it stood. What its owner's window tells is null when the script could not read it.</summary>
public sealed record RoomCopyPet
{
    public string? Name { get; init; }

    /// <summary>The client's pet figure: type, palette, colour, then its custom parts.</summary>
    public string? Figure { get; init; }

    public int X { get; init; }
    public int Y { get; init; }
    public double Z { get; init; }
    public int Rotation { get; init; }
    public bool Saddle { get; init; }
    public int? Level { get; init; }
    public int? Experience { get; init; }
    public int? Energy { get; init; }
    public int? Happiness { get; init; }
    public int? Respect { get; init; }
    public int? Rarity { get; init; }
    public int? Breed { get; init; }
}
