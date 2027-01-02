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
using Turbo.Gamedata.ClientReleases.Imager;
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
/// <see cref="IClientReleaseService"/>: the live release in <c>client_releases</c>, with its zip in
/// a folder (<see cref="ClientReleaseStore"/>), and one job at a time that builds the client
/// from the hotel's repository (<see cref="ClientSourceBuild"/>) and publishes it
/// (<see cref="ClientDeployRun"/>), with its imager while the hotel has that on
/// (<see cref="ClientImager"/>). As the server starts it publishes the live release again when an
/// update gave the server other packets than the client players load.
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
    ClientImager imager,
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

    // Held from the moment the imager is turned on or off until what that takes was started, so that
    // who turned it sees that.
    private readonly SemaphoreSlim _following = new(1, 1);

    private CancellationTokenRegistration _started;
    private IDisposable? _changes;
    private bool _imagerOn;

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

    public async Task<ClientReleaseSnapshot?> GetLiveReleaseAsync(CancellationToken ct) =>
        await FindLiveAsync(ct).ConfigureAwait(false) is { } live
            ? live.ToSnapshot(ProblemOf(live.Id))
            : null;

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
                    var built = await BuildReleaseAsync(
                            repository,
                            from,
                            chosen,
                            player,
                            progress,
                            token
                        )
                        .ConfigureAwait(false);

                    job.ReleaseId = built.Release.Id;

                    var outcome = await DeployBuiltAsync(built.Release, progress, token)
                        .ConfigureAwait(false);

                    // Last: players have the client by now, whatever becomes of its imager.
                    return
                        await DrawAsync(built, progress, token).ConfigureAwait(false) is { } drawn
                        ? $"{outcome} {drawn}"
                        : outcome;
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
                finally
                {
                    await imager.TidyAsync().ConfigureAwait(false);
                }
            }
        );
    }

    public async Task<ClientImagerSnapshot> GetImagerAsync(CancellationToken ct)
    {
        await _following.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            return await imager.GetAsync().ConfigureAwait(false);
        }
        finally
        {
            _following.Release();
        }
    }

    public Task RestartImagerAsync(CancellationToken ct)
    {
        // The job hands over the imager it built, which this would ask for the one before over.
        RefuseWhileRunning();

        return imager.RestartAsync(ct);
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
        // Here, for the setup changes settings too, and builds nothing itself.
        _imagerOn = imager.On;
        _changes = config.OnChange(options =>
        {
            if (options.RunImager == _imagerOn)
                return;

            _imagerOn = options.RunImager;
            FollowAsync(lifetime.ApplicationStopping)
                .LogAndForget(logger, "have the imager run as the hotel wants it");
        });
        // Once everything runs: the server's packet ids are read as it starts.
        _started = lifetime.ApplicationStarted.Register(() =>
        {
            TidyAsync(lifetime.ApplicationStopping)
                .LogAndForget(logger, "let go of the client releases no longer needed");
            StartImagerAsync(lifetime.ApplicationStopping)
                .LogAndForget(logger, "have the imager run as the hotel wants it");
            RepublishStaleAsync(lifetime.ApplicationStopping)
                .LogAndForget(logger, "publish the client again for this server's packets");
        });

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) =>
        _jobs.StopAsync(cancellationToken);

    public void Dispose()
    {
        _changes?.Dispose();
        _started.Dispose();
        _jobs.Dispose();
        _following.Dispose();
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

        // Asked for by the setup, another process, which may have just saved what to build too.
        if (repository.SeenCommit is null)
            await settings.CheckAsync(ct).ConfigureAwait(false);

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

    /// <summary>
    /// Has the service run the imager of the live client, or none while the hotel has it off. One that
    /// was not built yet is a job; what is being built now brings its own (<see cref="DrawAsync"/>).
    /// </summary>
    internal async Task FollowAsync(CancellationToken ct)
    {
        await _following.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var live = await FindLiveAsync(ct).ConfigureAwait(false);

            if (
                await imager.FollowAsync(live?.Build, ct).ConfigureAwait(false)
                || live is not { Source: ClientReleaseSource.Repository }
                || _jobs.Running
            )
                return;

            if (
                builder.Problem is null
                && await repositories.FindAsync(ct).ConfigureAwait(false) is { } repository
            )
                BuildImagerOf(live, repository);
        }
        finally
        {
            _following.Release();
        }
    }

    /// <summary>
    /// Once the server runs: what was turned on or off, or moved, while it did not. It builds no imager then, as
    /// one that takes the server down with it would do so at every start.
    /// </summary>
    private async Task StartImagerAsync(CancellationToken ct)
    {
        var live = await FindLiveAsync(ct).ConfigureAwait(false);

        await imager.FollowAsync(live?.Build, ct).ConfigureAwait(false);
        await imager.RefreshAsync(ct).ConfigureAwait(false);
        await imager.TidyAsync().ConfigureAwait(false);
    }

    private void BuildImagerOf(ClientReleaseEntity live, ClientRepositoryEntity repository)
    {
        var from = repositories.AccessOf(repository);

        Start(
            $"Build the imager of {live.Build}",
            new ClientJob(),
            NOBODY,
            async (_, progress, ct) =>
            {
                try
                {
                    var chosen = await builder
                        .FindAsync(from, repository.Branch, live.Build, ct)
                        .ConfigureAwait(false);
                    var commit = await builder
                        .FetchAsync(from, repository.Branch, chosen, progress, ct)
                        .ConfigureAwait(false);
                    var drawing = await builder
                        .BuildImagerAsync(commit, progress, ct)
                        .ConfigureAwait(false);

                    return drawing is null
                        ? throw new InvalidOperationException(
                            $"{live.Build} is from before the hotel could run the client's imager. Build and deploy a newer commit."
                        )
                        : await imager.HandOverAsync(drawing, progress, ct).ConfigureAwait(false);
                }
                finally
                {
                    await imager.TidyAsync().ConfigureAwait(false);
                }
            }
        );
    }

    /// <summary>
    /// Has the service run the imager of what just went live, and says what became of it; null when there
    /// is nothing to say. One that was turned on since the build began is built now.
    /// </summary>
    private async Task<string?> DrawAsync(
        BuiltRelease built,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        var drawing = built.Imager;

        if (!built.WithImager && imager.On)
        {
            try
            {
                drawing = await builder
                    .BuildImagerAsync(built.Commit, progress, ct)
                    .ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                return ex.Message;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return "Its imager was not built.";
            }
        }

        return drawing is null
            ? null
            : await imager.HandOverAsync(drawing, progress, ct).ConfigureAwait(false);
    }

    /// <summary>The release the running job has built; null for none, or none yet.</summary>
    private int? Deploying =>
        _jobs.Current is { Status: HostJobStatus.Running, Kind.ReleaseId: > 0 and var id }
            ? id
            : null;

    private async Task<BuiltRelease> BuildReleaseAsync(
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

        var withImager = imager.On;
        var built = await builder
            .BuildAsync(commit, withImager, progress, ct)
            .ConfigureAwait(false);
        var release = await KeepAsync(built.Client, player, repository.Branch, commit.Title, ct)
            .ConfigureAwait(false);

        return new BuiltRelease(release, commit, withImager, built.Imager);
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
            await TidyAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // The client is live: that is what the job was for. The next one tidies for both.
            logger.LogError(ex, "The client releases before the live one could not be dropped");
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
    /// Forgets every release but the live one and the one the running job has built: those before
    /// the live one, and what a server that stopped was publishing.
    /// </summary>
    internal Task TidyAsync(CancellationToken ct)
    {
        var deploying = Deploying;

        return DropAsync(x => !x.Live && x.Id != deploying, ct);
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

    /// <summary>A build that is to go live, and the imager made with it where the hotel had that on.</summary>
    private sealed record BuiltRelease(
        ClientReleaseEntity Release,
        GitCommit Commit,
        bool WithImager,
        ImagerBuild? Imager
    );
}
