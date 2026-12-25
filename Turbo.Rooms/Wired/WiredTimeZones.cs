using System;
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Wired;

/// <summary>Resolves the "now" that date and time conditions compare, in a named timezone.</summary>
public static partial class WiredTimeZones
{
    /// <summary>
    /// The zone each legacy name means on this host, found the first time it is asked for. A host
    /// without the links threw and caught a <see cref="TimeZoneNotFoundException"/>, after a probe
    /// of its zone files, every time a time or date condition naming one was asked: .NET keeps
    /// the zones it finds, not the names it does not. Keyed like <see cref="LegacyLinks"/>, so it
    /// holds at most one zone per legacy name.
    /// </summary>
    private static readonly ConcurrentDictionary<string, TimeZoneInfo> LegacyZones = new(
        StringComparer.OrdinalIgnoreCase
    );

    /// <summary>
    /// The zone a wired timezone name means: the system zone of that id, else the zone a legacy
    /// link of that name points to. Throws <see cref="TimeZoneNotFoundException"/> when neither exists.
    /// </summary>
    public static TimeZoneInfo Find(string timezoneId)
    {
        var id = timezoneId.Trim();

        // A lookup that throws is not kept: the next one asks the host again.
        return LegacyLinks.ContainsKey(id)
            ? LegacyZones.GetOrAdd(id, static name =>
                Resolve(name, OnThisHost)
                ?? throw new TimeZoneNotFoundException(
                    $"This host has neither the time zone '{name}' nor '{LegacyLinks[name]}', which it links to."
                )
            )
            : TimeZoneInfo.FindSystemTimeZoneById(id);
    }

    /// <summary>
    /// Whether a box's timezone names a zone of this host, or a legacy link to one; an empty one
    /// is the room's own.
    /// </summary>
    public static bool IsKnown(string? timezoneId) =>
        string.IsNullOrWhiteSpace(timezoneId) || Resolve(timezoneId.Trim(), OnThisHost) is not null;

    /// <summary>The zone a name means where <paramref name="host"/> finds the zones; null when unknown.</summary>
    internal static TimeZoneInfo? Resolve(string id, Func<string, TimeZoneInfo?> host) =>
        host(id) ?? (LegacyLinks.TryGetValue(id, out var link) ? host(link) : null);

    private static TimeZoneInfo? OnThisHost(string id) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : null;

    /// <summary>
    /// Local time in the timezone named by a box, falling back to the room wired timezone when
    /// the name is empty or unknown.
    /// </summary>
    public static DateTimeOffset GetLocalTime(RoomGrain roomGrain, string? timezoneId)
    {
        if (string.IsNullOrWhiteSpace(timezoneId))
            return roomGrain.WiredSystem.GetRoomLocalTime();

        try
        {
            return TimeZoneInfo.ConvertTime(roomGrain.UtcNow, Find(timezoneId));
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            roomGrain._logger.LogDebug(
                ex,
                "Unknown wired timezone {Timezone} in room {RoomId}; using the room timezone",
                timezoneId,
                roomGrain.RoomId
            );

            return roomGrain.WiredSystem.GetRoomLocalTime();
        }
    }
}
