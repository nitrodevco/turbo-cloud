using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Operations.Configuration;
using Turbo.Primitives.Availability;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Texts;

namespace Turbo.Operations.Updates;

/// <summary>
/// Restarts the hotel for a script that is about to put a new version live or to restart it, with the countdown
/// players are warned by (<see cref="IHotelAvailability"/>) in place of a SIGTERM. The script leaves a request in
/// <see cref="UpdatesConfig.Directory"/>, reads the answer there and waits for the process to end. It holds the next
/// start back meanwhile, so the hotel comes up on the new version. Staff call the restart off as any other, which the
/// script is told.
/// </summary>
public sealed class RestartHandoverService(
    IOptionsMonitor<UpdatesConfig> config,
    IOptionsMonitor<OperationsConfig> operations,
    IHotelAvailability availability,
    ISessionGateway sessionGateway,
    IHotelTextProvider textProvider,
    TimeProvider timeProvider,
    ILogger<RestartHandoverService> logger
) : BackgroundService
{
    private const string FOR_UPDATE = "update";
    private const string BY_ITSELF = "auto";

    /// <summary>The request being answered, and the countdown it was given; that is null once it was turned down.</summary>
    private (string Id, HotelAvailabilitySnapshot? Countdown)? _answered;

    /// <summary>Whether that countdown was started for it, and not one it came along with.</summary>
    private bool _started;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var folder = config.CurrentValue.Directory;

        if (folder.Length == 0)
            return;

        // One that is there already was asked of the process before this one.
        try
        {
            UpdateFolder.Delete(folder, UpdateFolder.RESTART);
            UpdateFolder.Delete(folder, UpdateFolder.RESTART_ANSWER);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Failed to clear the restart requests in {Folder}", folder);
        }

        using var timer = new PeriodicTimer(
            TimeSpan.FromMilliseconds(operations.CurrentValue.CountdownTickMs)
        );

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await TickAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping, which is what the script waits for.
        }
    }

    /// <summary>One look at the folder: answer a new request, and follow the one that was answered.</summary>
    public async Task TickAsync(CancellationToken ct)
    {
        var folder = config.CurrentValue.Directory;

        try
        {
            var asked = (
                await UpdateFolder.ReadAsync(folder, UpdateFolder.RESTART, ct).ConfigureAwait(false)
            )?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

            if (asked is not [var id, var what, var who, ..])
                Withdrawn(folder);
            else if (_answered?.Id != id)
                await AnswerAsync(folder, id, what, who, ct).ConfigureAwait(false);
            else
                await FollowAsync(folder, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to handle the restart request in {Folder}", folder);
        }
    }

    private async Task AnswerAsync(
        string folder,
        string id,
        string what,
        string who,
        CancellationToken ct
    )
    {
        var current = availability.Current;

        _started = false;

        // A restart opens the hotel again. What closes it was meant, so only somebody who asks for the restart
        // themselves gets past a maintenance.
        var closed =
            current.Phase is HotelAvailabilityPhase.ShutdownScheduled && !current.Restart
                ? "a shutdown is counting down"
            : current.Phase is HotelAvailabilityPhase.ShuttingDown && !current.Restart
                ? "the hotel is shutting down"
            : who != BY_ITSELF ? null
            : current.Phase is HotelAvailabilityPhase.MaintenanceScheduled
                ? "a maintenance is counting down"
            : current.Phase is HotelAvailabilityPhase.Maintenance ? "the hotel is in maintenance"
            : null;

        if (closed is null && !IsRestarting(current))
        {
            var delay =
                sessionGateway.GetOnlinePlayerIds().Count == 0
                    ? TimeSpan.Zero
                    : TimeSpan.FromMinutes(Math.Max(0, config.CurrentValue.CountdownMinutes));
            var reason =
                what == FOR_UPDATE
                    ? await AvailabilityMessages.UpdatingAsync(textProvider, ct)
                    : string.Empty;

            // Whatever began to close it since.
            if (availability.ScheduleRestart(delay, reason))
                _started = true;
            else
                closed = "the hotel is shutting down";

            current = availability.Current;
        }

        if (closed is not null)
        {
            logger.LogInformation("Refused a restart for the {What}: {Reason}", what, closed);
            _answered = (id, null);
            await SayAsync(folder, $"{id} refused {closed}", ct).ConfigureAwait(false);

            return;
        }

        logger.LogInformation("The hotel restarts for the {What} at {At}", what, current.AtUtc);
        _answered = (id, current);
        await SayWhereItStandsAsync(folder, id, current, ct).ConfigureAwait(false);
    }

    private async Task FollowAsync(string folder, CancellationToken ct)
    {
        if (_answered is not { Countdown: { } countdown } answered)
            return;

        var current = availability.Current;

        if (ReferenceEquals(current, countdown))
            return;

        // Another restart in its place, sooner or later, is as good.
        _started = false;
        _answered = (answered.Id, current);
        await SayWhereItStandsAsync(folder, answered.Id, current, ct).ConfigureAwait(false);
    }

    /// <summary>The script gave up, or there never was one. Nobody waits for the countdown it was given.</summary>
    private void Withdrawn(string folder)
    {
        if (_answered is not { } answered)
            return;

        if (_started && ReferenceEquals(availability.Current, answered.Countdown))
        {
            logger.LogInformation("The script that asked for a restart is gone: calling it off");
            availability.Cancel();
        }

        _answered = null;
        UpdateFolder.Delete(folder, UpdateFolder.RESTART_ANSWER);
    }

    private static bool IsRestarting(HotelAvailabilitySnapshot current) =>
        current
            is {
                Restart: true,
                Phase: HotelAvailabilityPhase.ShutdownScheduled
                    or HotelAvailabilityPhase.ShuttingDown
            };

    private async Task SayWhereItStandsAsync(
        string folder,
        string id,
        HotelAvailabilitySnapshot current,
        CancellationToken ct
    )
    {
        if (!IsRestarting(current))
        {
            logger.LogInformation("The restart a script asked for was called off");
            _answered = (id, null);
            await SayAsync(folder, $"{id} called-off", ct).ConfigureAwait(false);

            return;
        }

        // Once the countdown has run out there is no time in it any more: the hotel is closing now.
        var at = current.AtUtc is { } end
            ? new DateTimeOffset(end, TimeSpan.Zero)
            : timeProvider.GetUtcNow();
        var seconds = at.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

        await SayAsync(folder, $"{id} counting {seconds}", ct).ConfigureAwait(false);
    }

    private Task SayAsync(string folder, string answer, CancellationToken ct) =>
        UpdateFolder.WriteAsync(folder, UpdateFolder.RESTART_ANSWER, answer + "\n", ct);
}
