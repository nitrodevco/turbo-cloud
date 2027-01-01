using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Database.Context;
using Turbo.Database.Entities.ClientReleases;
using Turbo.Database.Extensions;
using Turbo.Gamedata.Assets.Publishing;
using Turbo.Gamedata.ClientReleases.Building;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.ClientReleases;
using Turbo.Primitives.ClientReleases.Enums;
using Turbo.Primitives.ClientReleases.Snapshots;
using Turbo.Primitives.Crypto;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Settings;
using Turbo.Runtime.Jobs;

namespace Turbo.Gamedata.ClientReleases;

/// <summary>
/// <see cref="IClientReleaseService"/>: releases in <c>client_releases</c>, the live one with its
/// zip in a folder (<see cref="ClientReleaseStore"/>), and one job at a time that builds the client
/// from the hotel's repository (<see cref="ClientSourceBuild"/>) and publishes it
/// (<see cref="ClientDeployRun"/>). As the server starts it publishes the live release again when
/// an update gave the server other packets than the client players load.
/// </summary>
internal sealed class ClientReleaseService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IPacketProtocol protocol,
    IRsaKeyPairs keyPairs,
    ClientReleaseStore store,
    PublishTargetAccess access,
    ClientDeployRun run,
    ClientRepositories repositories,
    ClientSourceBuild builder,
    IAssetBundleStore assets,
    IServerSettings settings,
    IOptionsMonitor<ClientUpdateConfig> config,
    IHostApplicationLifetime lifetime,
    TimeProvider time,
    ILogger<ClientReleaseService> logger
) : IClientReleaseService, IHostedService, IDisposable
{
    private const string NO_TARGET =
        "There is nowhere to publish the client to. Add a target first.";

    private const string NO_REPOSITORY =
        "There is no repository to build the client from. Set one first.";

    /// <summary>The setting building a chosen commit turns off.</summary>
    private const string DEPLOY_ON_PUSH_PATH =
        $"{ClientUpdateConfig.SECTION_NAME}:{nameof(ClientUpdateConfig.DeployOnPush)}";

    /// <summary>How many of a branch's commits staff are shown to choose from; an older one is named by its hash.</summary>
    private const int COMMITS_LISTED = 30;

    /// <summary>Whom what no staff started is recorded as.</summary>
    private static readonly PlayerId NOBODY = new(0);

    private readonly HostJobs<ClientJob> _jobs = new(
        "client",
        config.CurrentValue.JobLogLimit,
        lifetime,
        time,
        logger,
        // Each says in words why the client was not changed.
        expected: ex => ex is InvalidOperationException or ArgumentException or TimeoutException
    );

    private CancellationTokenRegistration _started;

    public ClientReleaseStatusSnapshot GetStatus()
    {
        var options = config.CurrentValue;

        return new ClientReleaseStatusSnapshot
        {
            Revision = protocol.Revision,
            Encrypts = keyPairs.GivenToClients,
            ShuffleOnRelease = options.ShuffleOnRelease,
            DeployOnPush = options.DeployOnPush,
            BuildProblem = builder.Problem,
            Job = _jobs.Current is { } job ? Snapshot(job) : null,
        };
    }

    public async Task<IReadOnlyList<ClientReleaseSnapshot>> ListReleasesAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        // One that is not published is the running job's, and goes with it.
        var rows = await dbCtx
            .ClientReleases.AsNoTracking()
            .Where(x => x.PublishedAt != null)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return
        [
            .. rows.OrderByDescending(x => x.PublishedAt)
                .ThenByDescending(x => x.Id)
                .Select(x => x.ToSnapshot(x.Live ? ProblemOf(x.Id) : null)),
        ];
    }

    public async Task<ClientJobSnapshot> PublishAgainAsync(PlayerId player, CancellationToken ct)
    {
        var live = await FindLiveAsync(ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("No client is live yet. Build one.");
        var targets = await TargetsAsync(ct).ConfigureAwait(false);

        if (targets.Count == 0)
            throw new InvalidOperationException(NO_TARGET);

        return Start(
            $"Publish client {live.Build} again",
            PlanFor(live, targets, config.CurrentValue.ShuffleOnRelease),
            player
        );
    }

    public async Task<IReadOnlyList<ClientCommitSnapshot>> ListCommitsAsync(CancellationToken ct)
    {
        var repository = await repositories.FindAsync(ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException(NO_REPOSITORY);
        var commits = await builder
            .ReadHistoryAsync(repositories.AccessOf(repository), repository.Branch, ct)
            .ConfigureAwait(false);

        return
        [
            .. commits
                .Take(COMMITS_LISTED)
                .Select(x => new ClientCommitSnapshot(x.Hash, x.Title, x.CommittedAtUtc)),
        ];
    }

    public async Task<ClientJobSnapshot> BuildAsync(
        string? commit,
        PlayerId player,
        CancellationToken ct
    )
    {
        var repository = await repositories.FindAsync(ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException(NO_REPOSITORY);

        if (builder.Problem is { } problem)
            throw new InvalidOperationException(problem);

        var targets = await TargetsAsync(ct).ConfigureAwait(false);

        if (targets.Count == 0)
            throw new InvalidOperationException(NO_TARGET);

        // Said at once, not after minutes of building.
        RefuseUnreadable(targets);

        var from = repositories.AccessOf(repository);
        ChosenCommit? chosen = null;
        string? note = null;

        if (commit is not null)
        {
            RefuseWhileRunning();
            chosen = await builder
                .FindAsync(from, repository.Branch, commit, ct)
                .ConfigureAwait(false);

            // Who chooses a commit wants to stay there, and the next push would replace it.
            if (config.CurrentValue.DeployOnPush)
                note = await StopDeployingPushesAsync(player, ct).ConfigureAwait(false);
        }

        return Start(
            $"Build and deploy {chosen?.Commit.Name ?? repository.Branch}",
            new ClientJob(),
            player,
            async (job, progress, token) =>
            {
                if (note is not null)
                    progress.Log(note);

                try
                {
                    var release = await BuildReleaseAsync(
                            repository,
                            from,
                            chosen,
                            player,
                            progress,
                            token
                        )
                        .ConfigureAwait(false);

                    job.ReleaseId = release.Id;

                    return await DeployBuiltAsync(release, progress, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                    when (lifetime.ApplicationStopping.IsCancellationRequested)
                {
                    // The server stopped it, nobody else: a push is built once it is back.
                    await repositories
                        .SawAsync(repository, repository.SeenCommit, CancellationToken.None)
                        .ConfigureAwait(false);

                    throw;
                }
            }
        );
    }

    public async Task AskForBuildAsync(CancellationToken ct)
    {
        var repository = await repositories.FindAsync(ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException(NO_REPOSITORY);

        // A branch no commit was seen of is built at the next look, whoever deploys pushes.
        await repositories.SawAsync(repository, null, ct).ConfigureAwait(false);
    }

    public async Task<ClientRepositorySnapshot?> GetRepositoryAsync(CancellationToken ct) =>
        await repositories.FindAsync(ct).ConfigureAwait(false) is { } repository
            ? repositories.ToSnapshot(repository)
            : null;

    public Task<ClientBranchesSnapshot> ListBranchesAsync(
        ClientRepositoryEdit edit,
        CancellationToken ct
    ) => repositories.ListBranchesAsync(edit, ct);

    public async Task SaveRepositoryAsync(ClientRepositoryEdit edit, CancellationToken ct)
    {
        RefuseWhileRunning();

        if (await repositories.SaveAsync(edit, ct).ConfigureAwait(false) && !_jobs.Running)
            await builder.ClearAsync(ct).ConfigureAwait(false);
    }

    public async Task<bool> ForgetRepositoryAsync(CancellationToken ct)
    {
        RefuseWhileRunning();

        if (!await repositories.ForgetAsync(ct).ConfigureAwait(false))
            return false;

        await builder.ClearAsync(ct).ConfigureAwait(false);

        return true;
    }

    public bool CancelJob() => _jobs.Cancel();

    public async Task<IReadOnlyList<ClientPublishTargetSnapshot>> ListTargetsAsync(
        CancellationToken ct
    ) => [.. (await TargetsAsync(ct).ConfigureAwait(false)).Select(x => x.ToSnapshot())];

    public async Task<ClientPublishTargetSnapshot> CreateTargetAsync(
        PublishTargetEdit edit,
        CancellationToken ct
    )
    {
        PublishTargetAccess.Validate(edit, assets.Root, store.Root);

        var target = new ClientPublishTargetEntity { Name = "", Protocol = edit.Protocol };

        access.Apply(target, edit);

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        dbCtx.ClientPublishTargets.Add(target);
        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        logger.LogInformation(
            "Client target {TargetId} ({Name}) added: {Where}",
            target.Id,
            target.Name,
            PublishConnections.Where(target)
        );

        return target.ToSnapshot();
    }

    public async Task<ClientPublishTargetSnapshot?> UpdateTargetAsync(
        int targetId,
        PublishTargetEdit edit,
        CancellationToken ct
    )
    {
        PublishTargetAccess.Validate(edit, assets.Root, store.Root);
        RefuseWhileRunning();

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var target = await dbCtx
            .ClientPublishTargets.SingleOrDefaultAsync(x => x.Id == targetId, ct)
            .ConfigureAwait(false);

        if (target is null)
            return null;

        var before = PublishConnections.Where(target);

        access.Apply(target, edit);

        // Pointed somewhere else, what was sent to the place before is not there, nor its to delete.
        if (PublishConnections.Where(target) != before)
        {
            target.PublishedAt = null;
            target.Revision = null;
            await dbCtx
                .ClientPublishedFiles.Where(x => x.TargetEntityId == targetId)
                .ExecuteDeleteAsync(ct)
                .ConfigureAwait(false);
        }

        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        logger.LogInformation(
            "Client target {TargetId} ({Name}) changed: {Where}",
            target.Id,
            target.Name,
            PublishConnections.Where(target)
        );

        return target.ToSnapshot();
    }

    public async Task<bool> DeleteTargetAsync(int targetId, CancellationToken ct)
    {
        RefuseWhileRunning();

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var deleted = await dbCtx
            .ClientPublishTargets.Where(x => x.Id == targetId)
            .ExecuteDeleteAsync(ct)
            .ConfigureAwait(false);

        if (deleted > 0)
            logger.LogInformation("Client target {TargetId} removed", targetId);

        return deleted > 0;
    }

    public async Task<PublishTestResult?> TestTargetAsync(int targetId, CancellationToken ct) =>
        (await TargetsAsync(ct).ConfigureAwait(false)).FirstOrDefault(x => x.Id == targetId)
            is { } target
            ? await access.TestAsync(target, ct).ConfigureAwait(false)
            : null;

    public Task<bool> ForgetHostKeyAsync(int targetId, CancellationToken ct) =>
        access.ForgetHostKeyAsync<ClientPublishTargetEntity>(targetId, ct);

    public async Task PublishAgainAtStartAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        // As one whose switch was cut short.
        await dbCtx
            .ClientPublishTargets.ExecuteUpdateAsync(
                x => x.SetProperty(t => t.Revision, (string?)null),
                ct
            )
            .ConfigureAwait(false);
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        store.DropUnfinished();
        // Once everything runs: the server's packet ids are read as it starts.
        _started = lifetime.ApplicationStarted.Register(() =>
        {
            TidyAsync(lifetime.ApplicationStopping)
                .LogAndForget(logger, "let go of the client releases no longer needed");
            RepublishStaleAsync(lifetime.ApplicationStopping)
                .LogAndForget(logger, "publish the client again for this server's packets");
        });

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) =>
        _jobs.StopAsync(cancellationToken);

    public void Dispose()
    {
        _started.Dispose();
        _jobs.Dispose();
    }

    /// <summary>
    /// Publishes the live release again where the client has other ids than the server speaks: an
    /// update brought or dropped a packet, the server stopped in the middle of a switch, or it was
    /// asked to (<see cref="PublishAgainAtStartAsync"/>). It gets the ids spoken now, so nobody is
    /// disconnected. Null when every client is as it should be.
    /// </summary>
    internal async Task<ClientJobSnapshot?> RepublishStaleAsync(CancellationToken ct)
    {
        var targets = await TargetsAsync(ct).ConfigureAwait(false);

        if (!targets.Any(x => x.PublishedAt is not null && x.Revision != protocol.Revision))
            return null;

        if (await FindLiveAsync(ct).ConfigureAwait(false) is not { } live)
            return null;

        if (ProblemOf(live.Id) is { } problem)
        {
            logger.LogError(
                "Players can't enter: client {Build} has other packet ids than this server. {Problem}",
                live.Build,
                problem
            );

            return null;
        }

        return Start(
            $"Publish client {live.Build} again for this server's packets",
            PlanFor(live, targets, shuffle: false),
            NOBODY
        );
    }

    /// <summary>
    /// Looks at the repository, and builds and deploys what its branch is at when that is a push and
    /// the hotel deploys those, or when a build was asked for (<see cref="AskForBuildAsync"/>);
    /// otherwise it lets the push pass, so turning that on later builds only what is pushed from
    /// then on. Null when it starts nothing.
    /// </summary>
    internal async Task<ClientJobSnapshot?> DeployPushedAsync(CancellationToken ct)
    {
        // A push during a job is found by the first look after it.
        if (
            _jobs.Running
            || await repositories.FindAsync(ct).ConfigureAwait(false) is not { } repository
        )
            return null;

        string commit;

        try
        {
            commit = await repositories.LookAsync(repository, ct).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            // The look logged it, and the panel shows it.
            return null;
        }

        if (commit == repository.SeenCommit)
            return null;

        if (config.CurrentValue.DeployOnPush || repository.SeenCommit is null)
        {
            try
            {
                return await BuildAsync(null, NOBODY, ct).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                if (_jobs.Running || lifetime.ApplicationStopping.IsCancellationRequested)
                    return null;

                logger.LogWarning(
                    "The commit {Commit} of {Branch} was not built: {Reason}",
                    commit,
                    repository.Branch,
                    ex.Message
                );
            }
        }

        await repositories.SawAsync(repository, commit, ct).ConfigureAwait(false);

        return null;
    }

    /// <summary>The release the running job has built; null for none, or none yet.</summary>
    private int? Deploying =>
        _jobs.Current is { Status: HostJobStatus.Running, Kind.ReleaseId: > 0 and var id }
            ? id
            : null;

    private async Task<ClientReleaseEntity> BuildReleaseAsync(
        ClientRepositoryEntity repository,
        ClientRepositoryAccess from,
        ChosenCommit? chosen,
        PlayerId player,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        // Seen before it is built: one that fails is not tried again by itself, nor one that takes
        // the server down with it. What was pushed meanwhile is not built with a chosen commit,
        // and is let pass all the same.
        await repositories
            .SawAsync(
                repository,
                await repositories.LookAsync(repository, ct).ConfigureAwait(false),
                ct
            )
            .ConfigureAwait(false);

        var commit = await builder
            .FetchAsync(from, repository.Branch, chosen, progress, ct)
            .ConfigureAwait(false);

        // Pushed since the look, it is this build's as well.
        if (chosen is null)
            await repositories.SawAsync(repository, commit.Hash, ct).ConfigureAwait(false);

        return await KeepAsync(
                await builder.BuildAsync(commit, progress, ct).ConfigureAwait(false),
                player,
                repository.Branch,
                commit.Title,
                ct
            )
            .ConfigureAwait(false);
    }

    /// <summary>Makes a build a release.</summary>
    internal async Task<ClientReleaseEntity> KeepAsync(
        ClientReleaseStore.Packed packed,
        PlayerId player,
        string branch,
        string commit,
        CancellationToken ct
    )
    {
        var release = new ClientReleaseEntity
        {
            Build = packed.Record.Build!,
            Source = ClientReleaseSource.Repository,
            Size = packed.Size,
            PlayerId = player.Value,
            Branch = branch,
            CommitTitle =
                commit.Length > ClientReleaseEntity.COMMIT_TITLE_MAX_LENGTH
                    ? commit[..ClientReleaseEntity.COMMIT_TITLE_MAX_LENGTH]
                    : commit,
            // The database's own clock need not be on UTC.
            CreatedAt = time.GetUtcNow().UtcDateTime,
        };
        var kept = false;

        try
        {
            var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbCtxScope = dbCtx.ConfigureAwait(false);

            dbCtx.ClientReleases.Add(release);
            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
            store.Keep(packed, release.Id);
            kept = true;
        }
        finally
        {
            if (!kept)
                store.Drop(packed.Path);
        }

        logger.LogInformation(
            "Client release {ReleaseId} was built: {Build}",
            release.Id,
            release.Build
        );

        return release;
    }

    /// <summary>Publishes what the server just built; one that does not go live is not kept.</summary>
    internal async Task<string> DeployBuiltAsync(
        ClientReleaseEntity release,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        try
        {
            var plan = PlanFor(
                release,
                await TargetsAsync(ct).ConfigureAwait(false),
                config.CurrentValue.ShuffleOnRelease
            );

            return await RunAsync(plan, progress, ct).ConfigureAwait(false);
        }
        catch (Exception)
        {
            await DropUnpublishedAsync(release.Id).ConfigureAwait(false);

            throw;
        }
    }

    private async Task DropUnpublishedAsync(int releaseId)
    {
        try
        {
            await DropAsync(x => x.Id == releaseId && !x.Live, CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Why the deploy failed is what staff are told; the next start lets go of this one.
            logger.LogError(ex, "The client release {ReleaseId} could not be dropped", releaseId);
        }
    }

    /// <summary>What publishing the release does; refused in words where it can't be.</summary>
    private ClientDeployPlan PlanFor(
        ClientReleaseEntity release,
        IReadOnlyList<ClientPublishTargetEntity> targets,
        bool shuffle
    )
    {
        if (ProblemOf(release.Id) is { } problem)
            throw new InvalidOperationException(problem);

        // Refused here rather than in the job, so a password to enter again is said at once.
        RefuseUnreadable(targets);

        return new ClientDeployPlan
        {
            Release = release,
            Targets = targets,
            Shuffle = shuffle,
        };
    }

    /// <summary>Throws when a target's saved password or token no longer unseals.</summary>
    private void RefuseUnreadable(IReadOnlyList<ClientPublishTargetEntity> targets)
    {
        foreach (var target in targets)
        {
            access.PasswordOf(target);
            access.PurgeOf(target);
        }
    }

    private ClientJobSnapshot Start(string title, ClientDeployPlan plan, PlayerId player) =>
        Start(title, new ClientJob { ReleaseId = plan.Release.Id }, player, (_, progress, ct) =>
            RunAsync(plan, progress, ct)
        );

    private ClientJobSnapshot Start(
        string title,
        ClientJob job,
        PlayerId player,
        Func<ClientJob, IHostJobProgress, CancellationToken, Task<string>> work
    ) => Snapshot(_jobs.Start(job, title, player.Value, (progress, ct) => work(job, progress, ct)));

    private async Task<string> RunAsync(
        ClientDeployPlan plan,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        var outcome = await run.RunAsync(plan, progress, ct).ConfigureAwait(false);

        try
        {
            await TrimAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // The client is live: that is what the job was for. The next one trims for both.
            logger.LogError(ex, "The client releases before the live one could not be trimmed");
        }

        return outcome;
    }

    private void RefuseWhileRunning()
    {
        if (_jobs.Current is { Status: HostJobStatus.Running } job)
            throw new InvalidOperationException(
                $"{job.Title} is running; wait for it to finish, or stop it."
            );
    }

    /// <summary>Why this server can't publish the release, in words; null when it can.</summary>
    private string? ProblemOf(int releaseId)
    {
        try
        {
            return store.RecordOf(releaseId).ProblemWith(protocol.Manifest);
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
    }

    private async Task<ClientReleaseEntity?> FindLiveAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return await dbCtx
            .ClientReleases.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Live, ct)
            .ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<ClientPublishTargetEntity>> TargetsAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return await dbCtx
            .ClientPublishTargets.AsNoTracking()
            .OrderBy(x => x.Name)
            .ThenBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// What a server that stopped left: a build it was publishing. And what one from before kept:
    /// builds that were sent to it and waited, and the files of the releases before the live one.
    /// </summary>
    internal async Task TidyAsync(CancellationToken ct)
    {
        var deploying = Deploying;

        await DropAsync(x => x.PublishedAt == null && x.Id != deploying, ct).ConfigureAwait(false);
        await TrimAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Keeps as many of the last published releases as the hotel lists, and of those that are not
    /// live no files: one is built from its commit again.
    /// </summary>
    private async Task TrimAsync(CancellationToken ct)
    {
        var keep = Math.Max(1, config.CurrentValue.KeepReleases);
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var published = await dbCtx
            .ClientReleases.Where(x => x.PublishedAt != null)
            .OrderByDescending(x => x.Live)
            .ThenByDescending(x => x.PublishedAt)
            .ThenByDescending(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        dbCtx.ClientReleases.RemoveRange(published.Skip(keep));
        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        foreach (var release in published.Where(x => !x.Live))
            store.Delete(release.Id);
    }

    /// <summary>Forgets these releases and their files.</summary>
    private async Task DropAsync(
        Expression<Func<ClientReleaseEntity, bool>> which,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var dropped = await dbCtx.ClientReleases.Where(which).ToListAsync(ct).ConfigureAwait(false);

        dbCtx.ClientReleases.RemoveRange(dropped);
        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        foreach (var release in dropped)
            store.Delete(release.Id);
    }

    /// <summary>Turns auto deploy off, and says so or why it stays on: the environment may set it.</summary>
    private async Task<string> StopDeployingPushesAsync(PlayerId player, CancellationToken ct)
    {
        try
        {
            await settings
                .SaveAsync(DEPLOY_ON_PUSH_PATH, JsonSerializer.Serialize(false), player, ct)
                .ConfigureAwait(false);

            return "Auto deploy was turned off: the next push would replace this commit.";
        }
        catch (ArgumentException ex)
        {
            logger.LogWarning(ex, "Auto deploy could not be turned off for a chosen commit");

            return $"Auto deploy is still on, and the next push replaces this commit. {ex.Message}";
        }
    }

    private static ClientJobSnapshot Snapshot(HostJobSnapshot<ClientJob> job) =>
        new(
            job.Id,
            job.Title,
            job.Status switch
            {
                HostJobStatus.Running => ClientJobStatus.Running,
                HostJobStatus.Done => ClientJobStatus.Done,
                HostJobStatus.Canceled => ClientJobStatus.Canceled,
                _ => ClientJobStatus.Failed,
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
}
