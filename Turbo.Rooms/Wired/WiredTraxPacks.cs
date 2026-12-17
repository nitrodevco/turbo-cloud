using System;
using System.Globalization;
using Turbo.Primitives.Furniture.Snapshots;

namespace Turbo.Rooms.Wired;

/// <summary>
/// The Trax packs "Play Trax Sound" plays from and the numbers of their samples, as the client's
/// own list has them (habbo-js 140): packs 1 to 72 of nine samples each, in order, then 80 and 81.
/// </summary>
internal static class WiredTraxPacks
{
    public const int SAMPLES = 9;
    public const int DEFAULT = 80;

    private const int LAST_NUMBERED = 72;
    private const int FIRST_LATE = 80;
    private const int LAST_LATE = 81;
    private const int FIRST_LATE_SAMPLE = 737;

    private const string CLASS_PREFIX = "sound_set_";

    public static bool Exists(int pack) =>
        pack is (>= 1 and <= LAST_NUMBERED) or (>= FIRST_LATE and <= LAST_LATE);

    /// <summary>The client's id of a pack's sample, counted from 1.</summary>
    public static int SampleIdOf(int pack, int sample) =>
        pack <= LAST_NUMBERED
            ? ((pack - 1) * SAMPLES) + sample
            : FIRST_LATE_SAMPLE + ((pack - FIRST_LATE) * SAMPLES) + sample - 1;

    /// <summary>The pack a furni is (<c>sound_set_12</c>); null when it is none.</summary>
    public static int? PackOf(FurnitureDefinitionSnapshot definition) =>
        definition.Name.StartsWith(CLASS_PREFIX, StringComparison.Ordinal)
        && int.TryParse(
            definition.Name.AsSpan(CLASS_PREFIX.Length),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var pack
        )
        && Exists(pack)
            ? pack
            : null;
}
