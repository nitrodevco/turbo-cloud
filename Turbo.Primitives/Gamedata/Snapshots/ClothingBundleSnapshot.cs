using System.Collections.Immutable;

namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>
/// A clothing bundle as a piece would be made of it. A bundle holds only pictures: what kind of
/// clothing it is, whom it is for and how its layers are coloured are guesses from its name and
/// its pictures' names, for staff to look over.
/// </summary>
public sealed record ClothingBundleSnapshot
{
    public required string Name { get; init; }

    /// <summary>The kind of clothing guessed (<c>ch</c>, <c>ha</c>); null when nothing says.</summary>
    public required string? Kind { get; init; }

    /// <summary>Whom its name says it is for, as a piece's record writes it: <c>M</c>, <c>F</c> or <c>U</c>.</summary>
    public required string Gender { get; init; }

    /// <summary>What it draws, a layer after the other; none when it holds nothing a piece can name.</summary>
    public required ImmutableArray<ClothingBundlePart> Parts { get; init; }

    /// <summary>What the hotel's own file of the name draws for a piece and this one does not.</summary>
    public required ImmutableArray<ClothingBundlePart> Lost { get; init; }

    /// <summary>The pieces that are drawn from it already, by id.</summary>
    public required ImmutableArray<int> Pieces { get; init; }

    /// <summary>All of it as its own pictures draw it, as a PNG; null when they can't be read.</summary>
    public required byte[]? Picture { get; init; }

    public required ImmutableArray<ClothingLayerPicture> Layers { get; init; }
}
