using System.Collections.Immutable;

namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>A piece of clothing to make of a bundle the hotel has, as staff filled it in.</summary>
public sealed record ClothingPieceDraft
{
    public required string Bundle { get; init; }

    /// <summary>The parts, in the order they are drawn.</summary>
    public required ImmutableArray<ClothingPartDraft> Parts { get; init; }

    /// <summary>
    /// The piece these parts are added to, which keeps everything else it has; null for a new one,
    /// which is what the rest says.
    /// </summary>
    public int? PieceId { get; init; }

    /// <summary>The kind of clothing (<c>ch</c>, <c>ha</c>).</summary>
    public string Kind { get; init; } = string.Empty;

    /// <summary>Whom it is for, as a piece's record writes it: <c>M</c>, <c>F</c> or <c>U</c>.</summary>
    public string Gender { get; init; } = "U";

    /// <summary>The club level it takes to wear it; 0 for none.</summary>
    public int Club { get; init; }

    /// <summary>Only a player who owns it may wear it, as a clothing furni gives it.</summary>
    public bool Owned { get; init; }

    /// <summary>The part types hidden while it is worn.</summary>
    public ImmutableArray<string> Hides { get; init; } = [];
}
