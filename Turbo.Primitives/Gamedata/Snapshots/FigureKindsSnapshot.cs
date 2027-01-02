using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>The kinds of clothing, each with how many pieces it has, and the id a new piece takes.</summary>
[GenerateSerializer, Immutable]
public sealed record FigureKindsSnapshot
{
    [Id(0)]
    public required ImmutableArray<FigureKindSnapshot> Kinds { get; init; }

    /// <summary>
    /// The next free piece id of the hotel's own range (<see cref="CustomNumbers.CLOTHING"/>):
    /// free in every kind, as a piece's id is, and neither given to a piece of Habbo's the hotel
    /// removed nor one of the client's own. Null when the range is full.
    /// </summary>
    [Id(1)]
    public required int? NextSetId { get; init; }
}

/// <summary>A kind of clothing, and how many pieces it has.</summary>
[GenerateSerializer, Immutable]
public sealed record FigureKindSnapshot
{
    [Id(0)]
    public required FigureEntrySnapshot Entry { get; init; }

    [Id(1)]
    public required int Pieces { get; init; }
}
