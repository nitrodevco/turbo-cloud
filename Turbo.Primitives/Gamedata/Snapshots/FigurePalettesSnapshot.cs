using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>The palettes, and the numbers a new colour and a new palette take.</summary>
[GenerateSerializer, Immutable]
public sealed record FigurePalettesSnapshot
{
    [Id(0)]
    public required ImmutableArray<FigurePaletteSnapshot> Palettes { get; init; }

    /// <summary>
    /// The next free colour id of the hotel's own range
    /// (<see cref="CustomNumbers.CLOTHING_COLORS"/>): free in every palette, as a colour's id is,
    /// and neither given to a colour of Habbo's the hotel removed nor one of the client's own.
    /// Null when the range is full.
    /// </summary>
    [Id(1)]
    public required int? NextColorId { get; init; }

    /// <summary>The next free palette id, above every palette's.</summary>
    [Id(2)]
    public required int NextPaletteId { get; init; }
}
