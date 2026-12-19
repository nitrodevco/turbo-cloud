using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Turbo.Primitives.Gamedata;

namespace Turbo.Gamedata.HotelView;

/// <summary>
/// The pictures a reception's variable shows from the client's image library
/// (<see cref="ClientImageVariables.IMAGE_LIBRARY"/>), by their path under it: a background's or a promo's, which address it
/// (<c>${image.library.url}reception/hill.png</c>); a moving object's, which names its file
/// alone (<c>&lt;image&gt;;&lt;type&gt;;&lt;numbers&gt;</c>, as nitro-next's
/// <c>movingBackgroundObjects.ts</c> reads it); and a promo's elements (its <c>.conf</c>,
/// <c>type,arg,...</c> split by <c>;</c>), whose pictures the client puts under the library
/// itself (<c>HotelViewGenericWidget</c>). A picture with a full address is not the library's.
/// </summary>
internal static partial class HotelViewPictures
{
    private const string ADDRESS = "${" + ClientImageVariables.IMAGE_LIBRARY + "}";
    private const string RECEPTION = "reception/";

    /// <summary>The most frames looked for: far more than an animation has, a bound on the number Habbo's file gives.</summary>
    private const int FRAMES_MAX = 100;

    /// <summary>A community goal's meter has a picture for each of its levels, 0 to 3.</summary>
    private const int METER_LEVELS = 4;

    /// <summary>The badges' folder of the library, where a promo's reward badge is.</summary>
    private const string BADGES = "album1584/";

    /// <summary>
    /// The badge a <c>concurrentusersinfo</c> element shows when it names none
    /// (<c>HotelViewQuestWidgets.concurrentUsersBadgeAsset</c>).
    /// </summary>
    private const string CONCURRENT_USERS_BADGE = "ConcurrentUsersReward";

    private const string CONF = ".conf";

    /// <summary>
    /// What the reception draws whatever its variables say: the hotel's top behind the view
    /// (<c>HotelViewSlice</c>'s <c>background_hotel_top</c>), and the concurrent users meter at each
    /// tenth it shows, from 20 to 100 (<c>HotelViewQuestWidgets.concurrentUsersMeterAsset</c>).
    /// </summary>
    private static readonly IReadOnlyList<string> ALWAYS =
    [
        $"{RECEPTION}reception_backdrop_hotel_top_stretch.png",
        .. Enumerable.Range(2, 9).Select(x => $"{RECEPTION}challenge_meter_{x * 10}.png"),
    ];

    public static IEnumerable<string> Of(string key, string value) =>
        MovingObjectKey().IsMatch(key) ? OfMovingObject(value.Split(';'))
        : key.EndsWith(CONF, StringComparison.Ordinal) ? Addressed(value).Concat(OfElements(value))
        : Addressed(value);

    /// <summary>
    /// Every picture the reception shows from the library, as nitro-react's widgets load them: what
    /// its variables name (<paramref name="variables"/>, each as the client reads it) that the
    /// client reads from <paramref name="now"/> on (<see cref="HotelViewInUse"/>), the promo
    /// articles' (<paramref name="articles"/>, paths under the library), each expiring page's teaser
    /// (<c>reception/catalog_teaser_&lt;page&gt;.png</c>), each community goal's meter
    /// (<c>reception/meter_level_&lt;0-3&gt;_&lt;goal&gt;.png</c>) and prize
    /// (<c>reception/&lt;goal&gt;Reward.png</c>, <c>HotelViewCompetitionPrizesWidget</c>), and what it
    /// always draws (<see cref="ALWAYS"/>).
    /// </summary>
    public static IEnumerable<string> Shown(
        IReadOnlyDictionary<string, string> variables,
        DateTimeOffset now,
        IEnumerable<string> articles,
        IEnumerable<string> pages,
        IEnumerable<string> goals
    )
    {
        var inUse = HotelViewInUse.From(key => variables.GetValueOrDefault(key) ?? "", now);

        return variables
            .Where(x => inUse.Has(x.Key))
            .SelectMany(x => Of(x.Key, x.Value))
            .Concat(articles.Select(x => x.Trim()).Where(x => x.Length > 0 && !x.Contains("//")))
            .Concat(
                pages
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => $"{RECEPTION}catalog_teaser_{x}.png")
            )
            .Concat(
                goals
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .SelectMany(goal =>
                        Enumerable
                            .Range(0, METER_LEVELS)
                            .Select(level => $"{RECEPTION}meter_level_{level}_{goal}.png")
                            .Append($"{RECEPTION}{goal}Reward.png")
                    )
            )
            .Concat(ALWAYS);
    }

    /// <summary>
    /// What writes a value's full addresses of Habbo's image library (<paramref name="habboLibrary"/>,
    /// whatever their scheme: Habbo writes its backgrounds as
    /// <c>https://images.habbo.com/c_images/reception/...</c> and its bonus rare's picture as
    /// <c>//images.habbo.com/c_images/...</c>) as the client's own library's,
    /// <c>${image.library.url}reception/...</c>: the picture then loads from wherever the hotel's
    /// library is, its own copy once that is the hotel's, and Habbo's while it is Habbo's.
    /// </summary>
    public static Func<string, string> OntoLibrary(string habboLibrary)
    {
        var start = habboLibrary.IndexOf("//", StringComparison.Ordinal);
        var root = start < 0 ? habboLibrary : habboLibrary[(start + 2)..];

        if (root.Length == 0)
            return value => value;

        var address = new Regex(
            $"(?:https?:)?//{Regex.Escape(root)}",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
        );

        // An evaluator, not a replacement text: ${...} in one names a group.
        return value => address.Replace(value, static _ => ADDRESS);
    }

    // A promo's layout and column hold theirs among other fields, split by ; and ,
    private static IEnumerable<string> Addressed(string value) =>
        value
            .Split([';', ','], StringSplitOptions.TrimEntries)
            .Where(x => x.StartsWith(ADDRESS, StringComparison.Ordinal))
            .Select(x => x[ADDRESS.Length..].Split('?', '#')[0])
            .Where(x => x.Length > 0);

    // A promo's elements, as the client reads them once its ${...} are filled: an image's path,
    // and a reward badge's or the concurrent users goal's badge, are under the library.
    private static IEnumerable<string> OfElements(string value) =>
        value
            .Split(';', StringSplitOptions.TrimEntries)
            .Select(x => x.Split(',', StringSplitOptions.TrimEntries))
            .Select(x =>
                x switch
                {
                    ["image", var path, ..] when !path.Contains('$') && !path.Contains("//") =>
                        path.Split('?', '#')[0],
                    ["rewardbadge", var badge, ..] when badge.Length > 0 => $"{BADGES}{badge}.png",
                    ["concurrentusersinfo", _, var badge, ..] when badge.Length > 0 =>
                        $"{BADGES}{badge}.png",
                    ["concurrentusersinfo", ..] => $"{BADGES}{CONCURRENT_USERS_BADGE}.png",
                    _ => "",
                }
            )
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
