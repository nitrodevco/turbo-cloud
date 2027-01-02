namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>A part a clothing bundle draws, by the type and number the bundle's file names it by.</summary>
public sealed record ClothingBundlePart
{
    /// <summary>What of the avatar it is: a shirt's <c>ch</c>, <c>ls</c> and <c>rs</c>.</summary>
    public required string Type { get; init; }

    /// <summary>The parts of one number are one layer of the piece.</summary>
    public required int Number { get; init; }

    /// <summary>Which of the piece's colours its layer is guessed to take: the first, the second, or 0 for none.</summary>
    public required int Color { get; init; }

    /// <summary>The hotel has the bundle, without this part.</summary>
    public required bool IsNew { get; init; }
}
