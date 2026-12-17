using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Turbo.Primitives.Competition;

namespace Turbo.Gamedata.HotelView;

/// <summary>
/// Which of the reception's variables the client reads from a time on. The view's own - its slots,
/// its backgrounds, its look, what its widgets read - it always does; a promo's
/// (<c>landing.view.&lt;code&gt;.widget</c>, <c>.conf</c>, <c>.layout</c>) or a background set's
/// only while a schedule shows the code, now or later: the slots that show scheduled promos
/// (<c>landing.view.dynamic.slot.&lt;n&gt;.conf</c>) and the backgrounds' (<c>landing.view.bgtiming</c>).
/// Habbo's variables keep every promo it ever ran, hundreds of codes, of which a dozen are in use.
/// </summary>
internal sealed partial class HotelViewInUse
{
    private const string SCHEDULED_WIDGET = "widgetcontainer";
    private const string BACKGROUND_SCHEDULE = HotelViewService.PREFIX + "bgtiming";

    /// <summary>The slots a schedule can be in: the widget grid's five.</summary>
    private static readonly int[] SLOTS = [1, 2, 3, 4, 5];

    /// <summary>
    /// The bottom slot's schedule, which the competition's hall of fame asks for wherever it is
    /// (<c>CommunityGoalHallOfFameWidget</c>): read whatever the slot holds.
    /// </summary>
    private static readonly string HALL_OF_FAME_SCHEDULE = SlotKey(6, "conf");

    /// <summary>The variables that say which codes are in use: the schedules, and whether a slot has one.</summary>
    public static readonly IReadOnlyList<string> DECIDED_BY =
    [
        BACKGROUND_SCHEDULE,
        HALL_OF_FAME_SCHEDULE,
        .. SLOTS.Select(x => SlotKey(x, "widget")),
        .. SLOTS.Select(x => SlotKey(x, "conf")),
    ];

    private readonly HashSet<string> _codes;
    private readonly HashSet<string> _schedules;

    private HotelViewInUse(HashSet<string> schedules, HashSet<string> codes)
    {
        _schedules = schedules;
        _codes = codes;
    }

    /// <summary>
    /// What is in use from <paramref name="now"/> on, by what <paramref name="read"/> gives for a key:
    /// its value as the client reads it, empty for none.
    /// </summary>
    public static HotelViewInUse From(Func<string, string> read, DateTimeOffset now)
    {
        HashSet<string> schedules =
        [
            with(StringComparer.Ordinal),
            BACKGROUND_SCHEDULE,
            HALL_OF_FAME_SCHEDULE,
            .. SLOTS
                .Where(x => read(SlotKey(x, "widget")) == SCHEDULED_WIDGET)
                .Select(x => SlotKey(x, "conf")),
        ];

        return new HotelViewInUse(
            schedules,
            [
                with(StringComparer.Ordinal),
                .. schedules.SelectMany(x => ReceptionSchedule.GetCodesFrom(read(x), now)),
            ]
        );
    }

    /// <summary>The codes in use, as one text: the same for two times the same promos and backgrounds are.</summary>
    public string Codes => string.Join(',', _codes.Order(StringComparer.Ordinal));

    /// <summary>Whether the variable is a schedule the reception goes by.</summary>
    public bool IsSchedule(string key) => _schedules.Contains(key);

    /// <summary>Whether the client reads the variable; any that is no promo's or background set's, it does.</summary>
    public bool Has(string key)
    {
        var match = CodeKeyPattern().Match(key);

        return !match.Success || _codes.Contains(match.Groups["code"].Value);
    }

    private static string SlotKey(int slot, string name) =>
        $"{HotelViewService.PREFIX}dynamic.slot.{slot}.{name}";

    // What the client reads under a code: a promo's widget, its column and its layout, a background
    // set's layers and moving objects, and the hall of fame's list. A layer's own variables
    // (landing.view.background_left.uri) have no code before them, so they are not matched.
    [GeneratedRegex(
        @"^landing\.view\.(?<code>[^.]+)\.(?:widget|conf|layout|background_[a-z_]+\.(?:uri|visible)|bgobject\.\d+|avatarlist\..+)$",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex CodeKeyPattern();
}
