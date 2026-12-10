using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Runtime.Jobs;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// <see cref="IAssetJobs"/> over the host's job runner (<see cref="HostJobs{TKind}"/>): one job
/// at a time, held in memory, canceled by <see cref="Cancel"/> and by the server stopping, which
/// waits for the job's final metadata save.
/// </summary>
internal sealed class AssetJobs(
    IOptions<AssetBundleConfig> config,
    IHostApplicationLifetime lifetime,
    TimeProvider time,
    ILogger<IAssetJobs> logger
) : IAssetJobs, IHostedService, IDisposable
{
    private readonly HostJobs<AssetJobKind> _jobs = new(
        "asset",
        config.Value.JobLogLimit,
        lifetime,
        time,
        logger
    );

    public AssetJobSnapshot? Current => _jobs.Current is { } job ? Snapshot(job) : null;

    public bool Running => _jobs.Running;

    public AssetJobSnapshot Start(
        AssetJobKind kind,
        string title,
        PlayerId player,
        Func<IAssetJobProgress, CancellationToken, Task<string>> work
    ) =>
        Snapshot(
            _jobs.Start(kind, title, player.Value, (progress, ct) =>
                work(new Progress(progress), ct)
            )
        );

    public bool Cancel() => _jobs.Cancel();

    public Task StartAsync(CancellationToken ct) => Task.CompletedTask;

    public Task StopAsync(CancellationToken ct) => _jobs.StopAsync(ct);

    public void Dispose() => _jobs.Dispose();

    private static AssetJobSnapshot Snapshot(HostJobSnapshot<AssetJobKind> job) =>
        new()
        {
            Id = job.Id,
            Kind = job.Kind,
            Title = job.Title,
            Status = job.Status switch
            {
                HostJobStatus.Running => AssetJobStatus.Running,
                HostJobStatus.Done => AssetJobStatus.Done,
                HostJobStatus.Canceled => AssetJobStatus.Canceled,
                _ => AssetJobStatus.Failed,
            },
            Phase = job.Phase,
            Total = job.Total,
            Done = job.Done,
            Failed = job.Failed,
            Log = job.Log,
            Error = job.Error,
            Result = job.Result,
            PlayerId = job.PlayerId,
            StartedAt = job.StartedAt,
            FinishedAt = job.FinishedAt,
        };

    /// <summary>The runner's progress as the one asset work is written against.</summary>
    private sealed class Progress(IHostJobProgress progress) : IAssetJobProgress
    {
        public void Step(string phase, int total) => progress.Step(phase, total);

        public void Advance(bool failed = false) => progress.Advance(failed);

        public void Log(string line) => progress.Log(line);
    }
}
