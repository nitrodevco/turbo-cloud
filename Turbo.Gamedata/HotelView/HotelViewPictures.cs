using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Turbo.Gamedata.HotelView;

/// <summary>
/// The pictures a reception's variable shows from the client's image library
/// (<see cref="LIBRARY"/>), by their path under it: a background's or a promo's, which address it
/// (<c>${image.library.url}reception/hill.png</c>), and a moving object's, which names its file
/// alone (<c>&lt;image&gt;;&lt;type&gt;;&lt;numbers&gt;</c>, as nitro-next's
/// <c>movingBackgroundObjects.ts</c> reads it). A picture with a full address is not the library's.
/// </summary>
internal static partial class HotelViewPictures
{
    /// <summary>The variable holding the library's address.</summary>
    public const string LIBRARY = "image.library.url";

    private const string ADDRESS = "${" + LIBRARY + "}";
    private const string RECEPTION = "reception/";

    /// <summary>The most frames looked for: far more than an animation has, a bound on the number Habbo's file gives.</summary>
    private const int FRAMES_MAX = 100;

    public static IEnumerable<string> Of(string key, string value) =>
        MovingObjectKey().IsMatch(key) ? OfMovingObject(value.Split(';')) : Addressed(value);

    // A promo's layout and column hold theirs among other fields, split by ; and ,
    private static IEnumerable<string> Addressed(string value) =>
        value
            .Split([';', ','], StringSplitOptions.TrimEntries)
            .Where(x => x.StartsWith(ADDRESS, StringComparison.Ordinal))
            .Select(x => x[ADDRESS.Length..].Split('?', '#')[0])
            .Where(x => x.Length > 0);

    private static IEnumerable<string> OfMovingObject(string[] fields) =>
        fields switch
        {
            ["", ..] or { Length: < 2 } => [],
            [var image, "randomwalk", ..] => [$"{image}.png"],
            [var image, "line" or "spiral", ..] => [$"{RECEPTION}{image}.png"],
            [var image, "animated", var frames, ..]
                when int.TryParse(
                    frames,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var count
                ) => Enumerable
                .Range(1, Math.Min(count, FRAMES_MAX))
                .Select(x => $"{RECEPTION}{image}{x}.png"),
            _ => [],
        };

    [GeneratedRegex(@"^landing\.view\.(?:[^.]+\.)?bgobject\.\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex MovingObjectKey();
}
