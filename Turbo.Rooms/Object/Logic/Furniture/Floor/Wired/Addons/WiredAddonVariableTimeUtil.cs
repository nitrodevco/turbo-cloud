using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;

/// <summary>
/// Derives calendar and duration values from the variable box on its tile. Param 0 is a
/// bitmask: the low 16 bits pick calendar fields of the instant (bit n for field n:
/// milliseconds, seconds, minutes, hours, day of week, day of month, day of year, week,
/// month, year), the high 16 bits pick whole units counted from 1970 up to that instant
/// (<c>time_util.advanced_info</c>; bit 19+n for unit n: milliseconds, seconds, minutes,
/// hours, days, weeks, months), so two of them subtract to the time between two instants.
/// Param 1 chooses the
/// instant: the value as a unix time in milliseconds, the creation time or the last update time.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class WiredAddonVariableTimeUtil(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredSubVariableAddonLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "wf_xtra_var_time_util";

    private const int MODE_VALUE = 0;
    private const int MODE_CREATED = 1;
    private const int MODE_UPDATED = 2;

    // The editor's SubVariableParam ids; a field is ticked when bit `id` of the mask is set.
    private static readonly (int bit, string name)[] CALENDAR_FIELDS =
    [
        (1, "milliseconds_of_seconds"),
        (2, "seconds_of_minute"),
        (3, "minute_of_hour"),
        (4, "hour_of_day"),
        (5, "day_of_week"),
        (6, "day_of_month"),
        (7, "day_of_year"),
        (8, "week_of_year"),
        (9, "month_of_year"),
        (10, "year"),
    ];

    private static readonly (int bit, string name)[] DURATION_FIELDS =
    [
        (20, "millisecond"),
        (21, "second"),
        (22, "minute"),
        (23, "hour"),
        (24, "day"),
        (25, "week"),
        (26, "month"),
    ];

    /// <summary>The variables it derives, each at its index (<see cref="WiredVariableId.OfBox(int, int)"/>).</summary>
    internal static readonly ImmutableArray<string> SUB_NAMES =
    [
        .. CALENDAR_FIELDS.Select(x => x.name),
        .. DURATION_FIELDS.Select(x => x.name),
    ];

    public override int WiredCode => (int)WiredAddonType.VARIABLE_TIME_UTIL;

    public override List<IWiredParamRule> GetIntParamRules() =>
        // A fresh box reads the creation time on the official server (defaults [0,1],
        // 2026-10-20T17-35-39-Open-wait). A mask of 65535 was kept and a time source of 5
        // stored as 2 (official client capture 2026-12-21, qlab-ctx29 a6).
        [WiredRules.AnyInt(), new WiredClampParamRule(MODE_VALUE, MODE_UPDATED, MODE_CREATED)];

    protected override IEnumerable<IWiredVariable> BuildSubVariables(
        FurnitureWiredVariableLogic parent,
        string parentName
    )
    {
        var mask = GetIntParamOrDefault(0, 0);
        var index = 0;

        foreach (var (bit, name) in CALENDAR_FIELDS)
        {
            var fieldIndex = index++;

            if ((mask & (1 << bit)) == 0)
                continue;

            var field = name;

            yield return Create(fieldIndex, parentName, field, parent, (p, key) =>
                Calendar(p, key, field)
            );
        }

        foreach (var (bit, name) in DURATION_FIELDS)
        {
            var fieldIndex = index++;

            if ((mask & (1 << bit)) == 0)
                continue;

            var unit = name;

            yield return Create(fieldIndex, parentName, unit, parent, (p, key) =>
                Duration(p, key, unit)
            );
        }
    }

    /// <summary>
    /// The last value read as an instant, a day short of the end of year 9999 so that every time
    /// zone can show it. A larger one names no date and reads as no value: it threw, and a throw
    /// out of a condition or a selector ends the room tick.
    /// </summary>
    private static readonly long LAST_INSTANT_MS = DateTimeOffset
        .MaxValue.AddDays(-1)
        .ToUnixTimeMilliseconds();

    private DateTimeOffset? ResolveInstant(IWiredVariable parent, WiredVariableKey key)
    {
        var mode = GetIntParamOrDefault(1, MODE_CREATED);

        switch (mode)
        {
            case MODE_CREATED:
            case MODE_UPDATED:
            {
                if (!parent.TryGetTimestamps(key, out var created, out var updated))
                    return null;

                var ms = mode == MODE_CREATED ? created : updated;

                return ms <= 0 ? null : DateTimeOffset.FromUnixTimeMilliseconds(ms);
            }
            // The value is a unix time in milliseconds, as Habbo reads it (official client capture
            // 2026-10-24, wired matrix addon.1002.R1: 90061 read as 00:01:30.061, 10/10).
            default:
                return parent.TryGetValue(key, out var value) && value.Value <= LAST_INSTANT_MS
                    ? DateTimeOffset.FromUnixTimeMilliseconds(Math.Max(0, value.Value))
                    : null;
        }
    }

    private WiredVariableValue? Calendar(IWiredVariable parent, WiredVariableKey key, string field)
    {
        if (ResolveInstant(parent, key) is not { } instant)
            return null;

        var local = TimeZoneInfo.ConvertTime(instant, WiredSystem.GetRoomTimeZone());

        return field switch
        {
            "milliseconds_of_seconds" => local.Millisecond,
            "seconds_of_minute" => local.Second,
            "minute_of_hour" => local.Minute,
            "hour_of_day" => local.Hour,
            "day_of_week" => ((int)local.DayOfWeek + 6) % 7 + 1,
            "day_of_month" => local.Day,
            "day_of_year" => local.DayOfYear,
            "week_of_year" => ISOWeek.GetWeekOfYear(local.DateTime),
            "month_of_year" => local.Month,
            "year" => local.Year,
            _ => null,
        };
    }

    private WiredVariableValue? Duration(IWiredVariable parent, WiredVariableKey key, string unit)
    {
        if (ResolveInstant(parent, key) is not { } instant)
            return null;

        var ms = instant.ToUnixTimeMilliseconds();
        var utc = instant.UtcDateTime;
        long amount = unit switch
        {
            "millisecond" => ms,
            "second" => ms / 1_000,
            "minute" => ms / 60_000,
            "hour" => ms / 3_600_000,
            "day" => ms / 86_400_000,
            "week" => ms / 604_800_000,
            "month" => (utc.Year - 1970) * 12L + utc.Month - 1,
            _ => 0,
        };

        return amount;
    }
}
