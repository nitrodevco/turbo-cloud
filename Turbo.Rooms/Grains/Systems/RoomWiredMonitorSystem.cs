using System;
using System.Collections.Immutable;
using System.Linq;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// The wired menu's monitor: how often each error was counted and when, the bubble one shows
/// (<c>.Notices</c>) and the room's log (<c>.Logs</c>). What a room may spend, and what stops an
/// execution that spends more, is <see cref="RoomWiredSystem"/>'s, which reports here.
/// </summary>
public sealed partial class RoomWiredMonitorSystem(RoomGrain roomGrain)
    : RoomGrainComponent(roomGrain)
{
    private readonly int[] _errorCounts = new int[WiredErrors.All.Length];
    private readonly long[] _errorLastMs = new long[WiredErrors.All.Length];

    // Outlives ClearErrorLogs, which empties the list and not the wait.
    private readonly long?[] _errorCountedAtMs = new long?[WiredErrors.All.Length];

    /// <summary>
    /// Counts a monitor error, writes it in the room's log and tells whom it concerns if it has a
    /// bubble, at most once per <c>WiredConfig.ErrorNoticeCooldownMs</c> for each error.
    /// Habbo's EXECUTION_CAP count equalled the bubbles it sent, one per 20 s while the room
    /// stayed over the cap (official client capture 2026-10-20), and its TRANSACTION_FAILURE count
    /// the "Wired error" lines of the room's log, 17 of 17 with many more failures between them
    /// (2026-12-25). That the other errors count the same is inferred.
    /// </summary>
    internal void RecordError(WiredErrorKind kind, long now)
    {
        var i = (int)kind;

        if (_errorCountedAtMs[i] is { } last && now - last < WiredConfig.ErrorNoticeCooldownMs)
            return;

        _errorCountedAtMs[i] = now;
        _errorCounts[i]++;
        _errorLastMs[i] = now;

        LogError(WiredErrors.All[i], now);
        SendErrorNotice(kind);
    }

    /// <summary>
    /// The room log's line of a counted error, with the room's wired usage and how many users are
    /// in it: "Wired error: TRANSACTION_FAILURE. (usage=0, users=1)" as ERROR, "Wired warning:
    /// CAMERA_NOT_CONTROLLED. (usage=0, users=1)" as WARN (official client capture 2026-12-25).
    /// </summary>
    private void LogError(WiredErrorDefinition error, long now)
    {
        var (level, kind) =
            error.Category == WiredErrors.CATEGORY_WARNING
                ? (WiredLogLevelType.Warning, "warning")
                : (WiredLogLevelType.Error, "error");

        RecordSystemLog(
            level,
            $"Wired {kind}: {error.Name}. (usage={(long)WiredSystem.GetExecutionCost(now)}, users={AvatarModule.Players.Count()})"
        );
    }

    /// <summary>
    /// All monitor errors in their fixed order; one that never happened has a count of 0 and
    /// -1 for the time since it last did.
    /// </summary>
    public ImmutableArray<WiredErrorLogSnapshot> GetErrorLogs(long now) =>
        WiredErrors
            .All.Select(
                (error, i) =>
                    new WiredErrorLogSnapshot
                    {
                        ErrorId = error.Id,
                        ErrorName = error.Name,
                        Category = error.Category,
                        ThrowCount = _errorCounts[i],
                        MsSinceLastOccurrence = _errorCounts[i] > 0 ? now - _errorLastMs[i] : -1,
                    }
            )
            .ToImmutableArray();

    public void ClearErrorLogs()
    {
        Array.Clear(_errorCounts);
        Array.Clear(_errorLastMs);
    }
}
