using System;
using System.Collections.Immutable;

namespace Turbo.Primitives.Updates.Snapshots;

/// <summary>
/// What the updater on this server last said. Without one that <see cref="Listens"/>, the hotel isn't updated from
/// the panel. <see cref="Asked"/> is whether it is still to begin on something it was asked.
/// </summary>
public sealed record HotelUpdatesSnapshot(
    bool Listens,
    bool Asked,
    DateTime? CheckedAt,
    ImmutableArray<HotelUpdatePartSnapshot> Parts,
    HotelUpdateRunSnapshot? Running,
    HotelUpdateResultSnapshot? Last,
    HotelUpdateAutomaticSnapshot Automatic
)
{
    /// <summary>A server without an updater.</summary>
    public static HotelUpdatesSnapshot None { get; } =
        new(false, false, null, [], null, null, new HotelUpdateAutomaticSnapshot([], null));
}
