namespace Turbo.Gamedata.Figures;

/// <summary>
/// A part of a pack's piece of clothing (<see cref="ClothingContentItem"/>): one a bundle draws,
/// by the number that bundle's file has for it, or one of Habbo's, by Habbo's number.
/// </summary>
internal sealed record ClothingContentPart
{
    /// <summary>The clothing bundle that draws it, in small letters; none for a part of Habbo's.</summary>
    public string? Bundle { get; init; }

    /// <summary>Habbo's number of a part of Habbo's.</summary>
    public int? Habbo { get; init; }

    public string? Type { get; init; }

    /// <summary>The number the bundle's file has for it.</summary>
    public int? Number { get; init; }

    /// <summary>Its place among the piece's parts of its type, from 0.</summary>
    public int Layer { get; init; }

    /// <summary>Which of the colours the piece is given it takes, from 1; 0 for none.</summary>
    public int Colour { get; init; }
}
