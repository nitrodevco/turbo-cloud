using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>
/// Habbo's reception as its external variables have it now, against the hotel's: each of its
/// variables with the hotel's beside it, the hotel's reception variables that are not among them,
/// and the pictures they show that the hotel lacks.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record HotelViewHabboPreview
{
    [Id(0)]
    public required string Domain { get; init; }

    /// <summary>Habbo's reception variables, by key, the hotel's value beside each.</summary>
    [Id(1)]
    public required ImmutableArray<HotelViewHabboEntry> Variables { get; init; }

    /// <summary>The hotel's reception variables that are not among Habbo's, by key.</summary>
    [Id(2)]
    public required ImmutableArray<string> Missing { get; init; }

    /// <summary>
    /// The pictures the variables show that the hotel's own image library has no file of, by their
    /// path under it (<c>web_promo_small/summer.png</c>), wherever the hotel's client loads them
    /// from now: copied, they are the hotel's to host.
    /// </summary>
    [Id(3)]
    public required ImmutableArray<string> Pictures { get; init; }
}
