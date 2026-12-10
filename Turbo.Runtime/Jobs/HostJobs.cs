using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Turbo.Runtime.Jobs;

/// <summary>
/// The background jobs of one feature (asset jobs, plugin jobs): one at a time, held in memory,
/// so a restart forgets the job and what it finished is kept. Its counters move as the work
/// reports and are read whole by <see cref="Current"/>; the work runs on the thread pool with a
/// token that <see cref="Cancel"/> and the server stopping both cancel. The feature's own class
/// owns one of these, shows its jobs as the feature's snapshot, and is the hosted service that
/// calls <see cref="StopAsync"/>, so shutdown waits for what the job still has to save.
/// </summary>
/// <param name="noun">What the jobs are, for the log and the refusals: "asset", "plugin".</param>
/// <param name="logLimit">The newest log lines a job keeps.</param>
/// <param name="expected">
/// Failures that are an answer for the panel, not an error in the server: they fail the job
/// without being logged as errors.
/// </param>
public sealed class HostJobs<TKind>(
    string noun,
    int logLimit,
    IHostApplicationLifetime lifetime,
    TimeProvider time,
    ILogger logger,
    Func<Exception, bool>? expected = null
) : IDisposable
{
    /// <summary>The error of a job that was canceled.</summary>
    public const string STOPPED = "Stopped before it finished.";

    private readonly int _logLimit = Math.Max(1, logLimit);
    private readonly Lock _lock = new();
    private readonly Queue<string> _log = new();

    private HostJobSnapshot<TKind>? _current;
    private CancellationTokenSource? _cancel;
    private Task _running = Task.CompletedTask;
    private Task? _stop;
    private bool _stopped;
    private string _phase = "";
    private int _total;
    private int _done;
    private int _failed;

    /// <summary>The job running, or the last one; null before the first.</summary>
    public HostJobSnapshot<TKind>? Current
    {
        get
        {
            lock (_lock)
            {
                return _current is null
                    ? null
                    : _current with
                    {
                        Phase = _phase,
                        Total = _total,
                        Done = _done,
                        Failed = _failed,
                        Log = [.. _log],
                    };
            }
        }
    }

    /// <summary>Whether a job is running now.</summary>
    public bool Running
    {
        get
        {
            lock (_lock)
                return _current?.Status == HostJobStatus.Running;
        }
    }

    /// <summary>
    /// Starts <paramref name="work"/> as a job and returns at once. The work returns its result in
    /// a line, or throws to fail. <paramref name="total"/> is the count the job starts with, for
    /// one whose steps are known before it runs. Throws <see cref="InvalidOperationException"/>
    /// while another job runs, and once the server is stopping.
    /// </summary>
    public HostJobSnapshot<TKind> Start(
        TKind kind,
        string title,
        int player,
        Func<IHostJobProgress, CancellationToken, Task<string>> work,
        int total = 0
    )
    {
        CancellationTokenSource cancel;
        HostJobSnapshot<TKind> job;

        lock (_lock)
        {
            if (_stopped || lifetime.ApplicationStopping.IsCancellationRequested)
                throw new InvalidOperationException(
                    $"The server is stopping; no {noun} job can start."
                );

            if (_current?.Status == HostJobStatus.Running)
                throw new InvalidOperationException(
                    $"{_current.Title} is running; wait for it to finish, or stop it."
                );

            _cancel?.Dispose();
            _cancel = cancel = CancellationTokenSource.CreateLinkedTokenSource(
                lifetime.ApplicationStopping
            );
            _log.Clear();
            _phase = "Starting";
            _total = Math.Max(0, total);
            _done = 0;
            _failed = 0;
            _current = job = new HostJobSnapshot<TKind>(
                Guid.NewGuid(),
                kind,
                title,
                HostJobStatus.Running,
                _phase,
                _total,
                0,
                0,
                [],
                null,
                null,
                player,
                time.GetUtcNow().UtcDateTime,
                null
            );

            // Admit and retain together so shutdown cannot miss an accepted job.
            // Not the request's token: the job outlives the request that started it.
            var token = cancel.Token;
            _running = Task.Run(() => RunAsync(job.Id, work, token), CancellationToken.None);
        }

        logger.LogInformation(
            "Player {PlayerId} started the {Noun} job {Title}",
            player,
            noun,
            title
        );

        return job;
    }

    /// <summary>Asks the job running to stop; false when none is.</summary>
    public bool Cancel()
    {
        lock (_lock)
        {
            if (_current?.Status != HostJobStatus.Running || _cancel is null)
                return false;

            _cancel.Cancel();

            return true;
        }
    }

    /// <summary>
    /// Lets no further job start, cancels the one running and waits for it, with whatever it saves
    /// on its way out. <paramref name="ct"/> bounds the wait; a later call still joins the job.
    /// </summary>
    public Task StopAsync(CancellationToken ct)
    {
        lock (_lock)
        {
            _stopped = true;
            return (_stop ??= StopCoreAsync(_running, _cancel)).WaitAsync(ct);
        }
    }

    public void Dispose()
    {
        lock (_lock)
            _cancel?.Dispose();
    }

    private static async Task StopCoreAsync(Task running, CancellationTokenSource? cancel)
    {
        if (cancel is not null)
            await cancel.CancelAsync().ConfigureAwait(false);
#pragma warning disable VSTHRD003 // The retained job runs on the pool and includes its final save.
        await running.ConfigureAwait(false);
#pragma warning restore VSTHRD003
    }

    private async Task RunAsync(
        Guid id,
        Func<IHostJobProgress, CancellationToken, Task<string>> work,
        CancellationToken ct
    )
    {
        var progress = new Progress(this, id);

        try
        {
            var result = await work(progress, ct).ConfigureAwait(false);

            Finish(id, HostJobStatus.Done, result, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Finish(id, HostJobStatus.Canceled, null, STOPPED);
        }
        catch (Exception ex)
        {
            if (expected?.Invoke(ex) != true)
                logger.LogError(ex, "The {Noun} job {JobId} failed", noun, id);

            Finish(id, HostJobStatus.Failed, null, ex.Message);
        }
    }

    private void Finish(Guid id, HostJobStatus status, string? result, string? error)
    {
        lock (_lock)
        {
            if (_current?.Id != id)
                return;

            _current = _current with
            {
                Status = status,
                Result = result,
                Error = error,
                FinishedAt = time.GetUtcNow().UtcDateTime,
            };
        }

        logger.LogInformation(
            "The {Noun} job {JobId} ended {Status}: {Result}",
            noun,
            id,
            status,
            result ?? error
        );
    }

    /// <summary>The work's reports, applied while the job is still the one running.</summary>
    private sealed class Progress(HostJobs<TKind> jobs, Guid id) : IHostJobProgress
    {
        public void Step(string phase, int total)
        {
            lock (jobs._lock)
            {
                if (jobs._current?.Id != id)
                    return;

                jobs._phase = phase;
                jobs._total = Math.Max(0, total);
                jobs._done = 0;
            }
        }

        public void Phase(string phase)
        {
            lock (jobs._lock)
            {
                if (jobs._current?.Id == id)
                    jobs._phase = phase;
            }
        }

        public void Advance(bool failed = false)
        {
            lock (jobs._lock)
            {
                if (jobs._current?.Id != id)
                    return;

                jobs._done++;

                if (failed)
                    jobs._failed++;
            }
        }

        public void Log(string line)
        {
            lock (jobs._lock)
            {
                if (jobs._current?.Id != id)
                    return;

                jobs._log.Enqueue(line);

                while (jobs._log.Count > jobs._logLimit)
                    jobs._log.Dequeue();
            }
        }
    }
}
