using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Turbo.Primitives.Competition;

/// <summary>
/// Resolves the reception's date/code schedules against server UTC time. The client supplies
/// semicolon-separated date,code entries and identifies replies by the original input string.
/// </summary>
public static class ReceptionSchedule
{
    /// <summary>The code of the latest entry started by now; empty before any.</summary>
    public static string GetCurrentCode(string schedule, DateTimeOffset now) =>
        Current(Read(schedule), now)?.Code ?? string.Empty;

    /// <summary>
    /// The codes the schedule shows from now on: the current one, and those of the entries still to
    /// start. One whose time is over is not among them, nor is an entry with no code or no time.
    /// </summary>
    public static IEnumerable<string> GetCodesFrom(string schedule, DateTimeOffset now) =>
        From(Read(schedule), now).Select(x => x.Code).Where(x => x.Length > 0).Distinct();

    /// <summary>
    /// The schedule without the entries whose time is over, the rest as they were written: what it
    /// answers from now on is the same.
    /// </summary>
    public static string WithoutPast(string schedule, DateTimeOffset now) =>
        string.Join(';', From(Read(schedule), now).Select(x => x.Text));

    public static int GetSecondsUntil(string time, DateTimeOffset now)
    {
        if (!TryParseTime(time, out var target))
            return 0;

        return (int)Math.Clamp(Math.Ceiling((target - now).TotalSeconds), 0, int.MaxValue);
    }

    /// <summary>The entry showing now, a later one of two at the same time; null before any.</summary>
    private static Entry? Current(List<Entry> entries, DateTimeOffset now)
    {
        Entry? current = null;

        foreach (var entry in entries)
            if (entry.StartsAt <= now && (current is null || entry.StartsAt >= current.StartsAt))
                current = entry;

        return current;
    }

    private static IEnumerable<Entry> From(List<Entry> entries, DateTimeOffset now)
    {
        var current = Current(entries, now);

        return entries.Where(x => x.StartsAt > now || ReferenceEquals(x, current));
    }

    /// <summary>The entries that have a time, in the order they were written.</summary>
    private static List<Entry> Read(string schedule)
    {
        var entries = new List<Entry>();

        foreach (var entry in schedule.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = entry.IndexOf(',');

            if (separator >= 0 && TryParseTime(entry[..separator], out var startsAt))
                entries.Add(new Entry(entry, startsAt, entry[(separator + 1)..].Trim()));
        }

        return entries;
    }

    private static bool TryParseTime(string value, out DateTimeOffset time) =>
        DateTimeOffset.TryParseExact(
            value.Trim(),
            ["yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss"],
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out time
        );

    /// <summary>One <c>date,code</c> of a schedule: from that time on, until a later one starts.</summary>
    private sealed record Entry(string Text, DateTimeOffset StartsAt, string Code);
}
