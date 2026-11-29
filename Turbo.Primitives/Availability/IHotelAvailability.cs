using System;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Messages.Outgoing.Availability;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Availability;

/// <summary>
/// Whether the hotel is open, and the maintenance or shutdown that is counting down. It lives in
/// the process: a restart opens the hotel again, which is what a restart is for.
/// </summary>
public interface IHotelAvailability
{
    HotelAvailabilitySnapshot Current { get; }

    /// <summary>
    /// Whether the player may log in now: always when the hotel is open, in maintenance only
    /// with <c>hotel.maintenance.bypass</c>, and never once it is shutting down.
    /// </summary>
    Task<bool> AdmitsAsync(PlayerId playerId, CancellationToken ct);

    /// <summary>
    /// What a login <see cref="AdmitsAsync"/> turned away is told, before its connection is
    /// closed. In maintenance, Habbo's own answer (<c>LoginFailedHotelClosed</c>): disconnected,
    /// and when the hotel opens again. Once it is stopping there is no opening time to name, so
    /// the hotel's words for a shutdown or a restart.
    /// </summary>
    Task<IComposer> LoginRefusalAsync(CancellationToken ct);

    /// <summary>
    /// What a player let in during a maintenance (the bypass) is told: the hotel is closed and
    /// opens again at the time players are told. Null while it is not in maintenance.
    /// </summary>
    InfoHotelClosedMessageComposer? ClosedNotice();

    /// <summary>
    /// Counts down to maintenance. Replaces a maintenance already scheduled; false when a
    /// shutdown is counting down, which wins.
    /// </summary>
    bool ScheduleMaintenance(TimeSpan delay, string reason);

    /// <summary>Counts down to closing the hotel down. Replaces anything scheduled.</summary>
    void ScheduleShutdown(TimeSpan delay, string reason);

    /// <summary>
    /// Counts down to a restart: a shutdown that ends the process with
    /// <c>Turbo:Operations:RestartExitCode</c>, for the host (Supervisor, systemd) to start it
    /// again. Replaces a maintenance or restart scheduled; false when a shutdown is counting down
    /// or under way, which it does not overrule. <paramref name="noticeLink"/> is where its
    /// countdown notice links to; empty, the hotel's default.
    /// </summary>
    bool ScheduleRestart(TimeSpan delay, string reason, string noticeLink = "");

    /// <summary>The longest countdown that may be started (<c>Turbo:Operations:MaxCountdownMinutes</c>).</summary>
    TimeSpan MaxCountdown { get; }

    /// <summary>What a restart ends the process with (<c>Turbo:Operations:RestartExitCode</c>).</summary>
    int RestartExitCode { get; }

    /// <summary>
    /// What the process exits with once the host has stopped: the restart exit code after a
    /// restart, 0 otherwise.
    /// </summary>
    int ExitCode { get; }

    /// <summary>
    /// Calls off a countdown, or ends a maintenance; false when the hotel was open, and when it is
    /// already shutting down, which nothing calls off.
    /// </summary>
    bool Cancel();
}
