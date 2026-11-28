using Orleans;

namespace Turbo.Primitives.Figures.Snapshots;

/// <summary>
/// A piece of clothing a player owns (<c>player_figure_sets</c>). One bound from a numbered
/// (limited) clothing furni carries that furni's number and the size of its series; any other
/// carries zero for both.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record PlayerFigureSetSnapshot
{
    [Id(0)]
    public required int SetId { get; init; }

    /// <summary>The number of the limited furni the set was bound from; 0 when not numbered.</summary>
    [Id(1)]
    public required int SerialNumber { get; init; }

    /// <summary>How many that furni's series has; 0 when not numbered or not known.</summary>
    [Id(2)]
    public required int SeriesSize { get; init; }

    public bool IsNumbered => SerialNumber > 0;
}
