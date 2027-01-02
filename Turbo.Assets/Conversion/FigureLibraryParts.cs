using System;
using System.Collections.Generic;
using System.Globalization;
using Turbo.Assets.Nitro;

namespace Turbo.Assets.Conversion;

/// <summary>
/// The parts a clothing library draws, as its pictures' names say them:
/// <c>&lt;size&gt;_&lt;action&gt;_&lt;type&gt;_&lt;number&gt;_&lt;direction&gt;_&lt;frame&gt;</c>
/// (<c>h_std_ch_3001_0_0</c>). The client finds a part's picture by building that name from the
/// type and number the figure data gives a piece's part, so the number in a library's names is
/// the number the part is known by - and the one to change when the hotel knows the part by
/// another (<see cref="Renumber"/>).
/// </summary>
public static class FigureLibraryParts
{
    /// <summary>Where a name's part type and number are, split by <c>_</c>, and the fewest pieces a part's name has.</summary>
    private const int TYPE_PIECE = 2;
    private const int NUMBER_PIECE = 3;
    private const int PIECES = 6;

    /// <summary>
    /// Every part the library's pictures are named for, each once, in the order they come: its
    /// assets', then its other names for them (the client finds a picture by either). A name
    /// whose number is not one (<c>h_std_ss_s03_0_0</c>) is no part a piece can name, and is left
    /// out.
    /// </summary>
    public static List<(string Type, int Number)> Read(NitroBundle bundle, string name)
    {
        var parts = new List<(string, int)>();
        var seen = new HashSet<(string, int)>();

        foreach (var picture in NitroPictureNames.Of(bundle, name))
            if (PartOf(picture) is { } part && seen.Add(part))
                parts.Add(part);

        return parts;
    }

    /// <summary>
    /// The library with the pictures of these parts renamed to the number each is given: in its
    /// assets (their names and the pictures they draw), its other names for them, and its sheet's
    /// frames. The same bundle when it has none of them.
    /// </summary>
    /// <param name="moved">The number each part has now, by its type and the number the library names it by.</param>
    public static NitroBundle Renumber(
        NitroBundle bundle,
        string name,
        IReadOnlyDictionary<(string Type, int Number), int> moved
    ) =>
        moved.Count == 0
            ? bundle
            : NitroPictureNames.Rename(bundle, name, x => Renamed(x, name, moved));

    private static string Renamed(
        string name,
        string library,
        IReadOnlyDictionary<(string Type, int Number), int> moved
    )
    {
        var prefix = $"{library}_";
        var bare =
            PartOf(name) is null && name.StartsWith(prefix, StringComparison.Ordinal)
                ? name[prefix.Length..]
                : name;

        if (PartOf(bare) is not { } part || !moved.TryGetValue(part, out var number))
            return name;

        var pieces = bare.Split('_');

        pieces[NUMBER_PIECE] = number.ToString(CultureInfo.InvariantCulture);

        return name[..^bare.Length] + string.Join('_', pieces);
    }

    /// <summary>The part a picture's name is for; null for a name that is no part's.</summary>
    internal static (string Type, int Number)? PartOf(string name)
    {
        var pieces = name.Split('_');

        return
            pieces.Length >= PIECES
            && pieces[0] is "h" or "sh"
            && pieces[TYPE_PIECE].Length > 0
            && int.TryParse(
                pieces[NUMBER_PIECE],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var number
            )
            ? (pieces[TYPE_PIECE], number)
            : null;
    }
}
