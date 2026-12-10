using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Plugins;
using Turbo.Runtime.GitHub;
using Turbo.Runtime.Jobs;

namespace Turbo.Plugins.Sources;

/// <summary>
/// What a plugin job's work reports through: the step it is on (of the steps it has) and lines
/// for its log.
/// </summary>
internal interface IPluginJobProgress
{
    void Step(string phase);

    void Log(string line);
}

/// <summary>
/// The plugin jobs (a check of the linked repositories, an update from one) over the host's job
/// runner (<see cref="HostJobs{TKind}"/>), as the asset jobs are: one at a time and in the
/// background, and the panel asks for <see cref="Current"/> while one runs. A plugin job counts
/// its steps, and its log ends with how it ended. The server stopping waits for the job, so an
/// install under way is finished or put back, not cut off.
/// </summary>
internal sealed class PluginJobs(
    IHostApplicationLifetime lifetime,
    TimeProvider time,
    ILogger<PluginJobs> logger
) : IHostedService, IDisposable
{
    /// <summary>The newest log lines a job keeps.</summary>
    public const int LOG_LIMIT = 200;

    private readonly HostJobs<PluginJobKind> _jobs = new(
        "plugin",
        LOG_LIMIT,
        lifetime,
        time,
        logger,
        static ex => ex is GitHubException or PluginJobFailure
    );

    public PluginJobSnapshot? Current => _jobs.Current is { } job ? Snapshot(job) : null;

    public bool Running => _jobs.Running;

    /// <summary>
    /// Starts <paramref name="work"/> as a job of <paramref name="steps"/> steps and returns at once.
    /// The work returns its result in a line, or throws to fail. Throws
    /// <see cref="InvalidOperationException"/> while another job runs, and once the server is
    /// stopping.
    /// </summary>
    public PluginJobSnapshot Start(
        PluginJobKind kind,
        string title,
        int steps,
        int player,
        Func<IPluginJobProgress, CancellationToken, Task<string>> work
    ) =>
        Snapshot(
            _jobs.Start(
                kind,
                title,
                player,
                async (progress, ct) =>
                {
                    var counted = new Progress(progress, steps);

                    try
                    {
                        var result = await work(counted, ct).ConfigureAwait(false);

                        counted.Finish();
                        progress.Log(result);

                        return result;
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        progress.Log(HostJobs<PluginJobKind>.STOPPED);

                        throw;
                    }
                    catch (Exception ex)
                    {
                        progress.Log(ex.Message);

                        throw;
                    }
                },
                steps
            )
        );

    public bool Cancel() => _jobs.Cancel();

    public Task StartAsync(CancellationToken ct) => Task.CompletedTask;

    public Task StopAsync(CancellationToken ct) => _jobs.StopAsync(ct);

    public void Dispose() => _jobs.Dispose();

    private static PluginJobSnapshot Snapshot(HostJobSnapshot<PluginJobKind> job) =>
        new(
            job.Id,
            job.Kind,
            job.Title,
            job.Status switch
            {
                HostJobStatus.Running => PluginJobStatus.Running,
                HostJobStatus.Done => PluginJobStatus.Done,
                HostJobStatus.Canceled => PluginJobStatus.Canceled,
                _ => PluginJobStatus.Failed,
            },
            job.Phase,
            job.Total,
            job.Done,
            job.Log,
            job.Result,
            job.Error,
            job.PlayerId,
            job.StartedAt,
            job.FinishedAt
        );

    /// <summary>
    /// A plugin job's steps over the runner's count: each step after the first finishes the one
    /// before it, and a job that ends well has finished them all.
    /// </summary>
    private sealed class Progress(IHostJobProgress progress, int steps) : IPluginJobProgress
    {
        private int _done;
        private bool _started;

        public void Step(string phase)
        {
            if (_started)
                Advance();

            _started = true;
            progress.Phase(phase);
            progress.Log(phase);
        }

        public void Log(string line) => progress.Log(line);

        public void Finish()
        {
            while (_done < steps)
                Advance();
        }

        private void Advance()
        {
            if (_done >= steps)
                return;

            _done++;
            progress.Advance();
        }
    }
}

/// <summary>A job that could not do what it was for, with why, for the panel (not an error in the server).</summary>
internal sealed class PluginJobFailure(string message) : Exception(message);
