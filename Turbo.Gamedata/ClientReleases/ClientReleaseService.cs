using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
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
/// <see cref="IClientReleaseService"/>: releases in <c>client_releases</c> with their zips in a
/// folder (<see cref="ClientReleaseStore"/>), and one job at a time that changes the client
/// (<see cref="ClientDeployRun"/>), after building it from the hotel's repository when that is
/// asked (<see cref="ClientSourceBuild"/>). As the server starts it publishes the live release again when
/// an update gave the server other packets than the client players load.
/// </summary>
internal sealed class ClientReleaseService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IPacketProtocol protocol,
    IRsaKeyPairs keyPairs,
    ClientReleaseStore store,
    PublishTargetAccess access,
    ClientBuildHook hook,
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
    private const string NOTHING_WAITS = "No shuffled packet ids are waiting for a client.";

    private const string NO_TARGET =
        "There is nowhere to publish the client to. Add a target first.";

    /// <summary>The setting a made token is saved as.</summary>
    private const string BUILD_TOKEN_PATH =
        $"{ClientUpdateConfig.SECTION_NAME}:{nameof(ClientUpdateConfig.BuildToken)}";

    /// <summary>How many random bytes a made token holds; it is shown as twice as many hex digits.</summary>
    private const int BUILD_TOKEN_BYTES = 32;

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

    public long UploadMaxBytes => store.UploadMaxBytes;

    public int ReloadNoticeSeconds => Math.Max(0, config.CurrentValue.ReloadNoticeSeconds);

    public int BuildRequestsPerMinute => config.CurrentValue.BuildRequestsPerMinute;

    public bool IsBuildToken(string? presented)
    {
        var expected = config.CurrentValue.BuildToken;

        return expected.Length > 0
            && presented is not null
            && CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(presented),
                Encoding.UTF8.GetBytes(expected)
            );
    }

    public async Task<string> MakeBuildTokenAsync(PlayerId player, CancellationToken ct)
    {
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(BUILD_TOKEN_BYTES));

        try
        {
            await settings
                .SaveAsync(BUILD_TOKEN_PATH, JsonSerializer.Serialize(token), player, ct)
                .ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            throw new InvalidOperationException(ex.Message, ex);
        }

        return token;
    }

    public async Task<ClientReleaseStatusSnapshot> GetStatusAsync(CancellationToken ct)
    {
        var pending = await protocol.ReadPendingAsync(ct).ConfigureAwait(false);
        var options = config.CurrentValue;

        return new ClientReleaseStatusSnapshot
        {
            Revision = protocol.Revision,
            PendingRevision = pending?.Revision,
            ActivatesAtUtc = pending is null ? null : Change?.ActivatesAtUtc,
            Encrypts = keyPairs.GivenToClients,
            ShuffleOnRelease = options.ShuffleOnRelease,
            DeployOnArrival = options.DeployOnArrival,
            DeployOnPush = options.DeployOnPush,
            BuildProblem = builder.Problem,
            HookConfigured = hook.Configured,
            BuildTokenConfigured = options.BuildToken.Length > 0,
            Job = _jobs.Current is { } job ? Snapshot(job) : null,
        };
    }

    public async Task<IReadOnlyList<ClientReleaseSnapshot>> ListReleasesAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await dbCtx
            .ClientReleases.AsNoTracking()
            .OrderByDescending(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return [.. rows.Select(x => x.ToSnapshot(ProblemOf(x.Id)))];
    }

    public async Task<ClientReleaseSnapshot> AddReleaseAsync(
        Stream zip,
        ClientReleaseSource source,
        PlayerId player,
        CancellationToken ct
    )
    {
        var arrived = await store.TakeAsync(zip, ct).ConfigureAwait(false);
        var release = await KeepAsync(arrived, source, player, null, null, ct)
            .ConfigureAwait(false);

        return release.ToSnapshot(arrived.Record.ProblemWith(protocol.Manifest));
    }

    public async Task<bool> DeleteReleaseAsync(int releaseId, CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var release = await dbCtx
            .ClientReleases.SingleOrDefaultAsync(x => x.Id == releaseId, ct)
            .ConfigureAwait(false);

        if (release is null)
            return false;

        if (release.Live)
            throw new InvalidOperationException("Players load that release. Deploy another first.");

        if (Deploying == releaseId)
            throw new InvalidOperationException("That release is being deployed; stop that first.");

        dbCtx.ClientReleases.Remove(release);
        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
        store.Delete(releaseId);

        return true;
    }

    public async Task<ClientJobSnapshot?> DeployAsync(
        int? releaseId,
        bool shuffle,
        PlayerId player,
        CancellationToken ct
    )
    {
        var release = await FindReleaseAsync(releaseId, ct).ConfigureAwait(false);

        if (release is null && releaseId is not null)
            return null;

        var targets = await TargetsAsync(ct).ConfigureAwait(false);

        if (targets.Count == 0 && (releaseId is not null || !hook.Configured))
            throw new InvalidOperationException(NO_TARGET);

        if (release is null && !hook.Configured)
            throw new InvalidOperationException("No client is live yet. Deploy a release.");

        var plan = await PlanDeployAsync(release, targets, shuffle, ct).ConfigureAwait(false);

        return Start(
            plan.Release is { } published
                ? $"Deploy client {published.Build}"
                : "Have the client built",
            plan,
            player
        );
    }

    public async Task<ClientJobSnapshot> BuildAsync(
        bool shuffle,
        PlayerId player,
        CancellationToken ct
    )
    {
        var repository = await repositories.FindAsync(ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                "There is no repository to build the client from. Set one first."
            );

        if (builder.Problem is { } problem)
            throw new InvalidOperationException(problem);

        var targets = await TargetsAsync(ct).ConfigureAwait(false);

        if (targets.Count == 0)
            throw new InvalidOperationException(NO_TARGET);

        // Said at once, not after minutes of building.
        RefuseUnreadable(targets);

        var from = repositories.AccessOf(repository);

        return Start(
            $"Build and deploy {repository.Branch}",
            new ClientJob(),
            player,
            async (job, progress, token) =>
            {
                try
                {
                    var release = await BuildReleaseAsync(repository, from, player, progress, token)
                        .ConfigureAwait(false);

                    job.ReleaseId = release.Id;

                    var plan = await PlanDeployAsync(
                            release,
                            await TargetsAsync(token).ConfigureAwait(false),
                            shuffle,
                            token
                        )
                        .ConfigureAwait(false);

                    return await RunAsync(plan, job, progress, token).ConfigureAwait(false);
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

    public async Task<string> DeployArrivedAsync(int releaseId, CancellationToken ct)
    {
        const string WAITS = "The hotel has the client. Deploy it in the panel, under Client.";

        if (!config.CurrentValue.DeployOnArrival)
            return WAITS;

        try
        {
            var job = await DeployAsync(releaseId, config.CurrentValue.ShuffleOnRelease, NOBODY, ct)
                .ConfigureAwait(false);

            return job is null ? WAITS : "The hotel has the client and is deploying it.";
        }
        catch (InvalidOperationException ex)
        {
            logger.LogWarning(
                "Client release {ReleaseId} was not deployed as it arrived: {Reason}",
                releaseId,
                ex.Message
            );

            return $"The hotel has the client, but did not deploy it: {ex.Message}";
        }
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
            builder.Clear();
    }

    public async Task<bool> ForgetRepositoryAsync(CancellationToken ct)
    {
        RefuseWhileRunning();

        if (!await repositories.ForgetAsync(ct).ConfigureAwait(false))
            return false;

        builder.Clear();

        return true;
    }

    public bool CancelJob() => _jobs.Cancel();

    public Task ShuffleAsync(CancellationToken ct)
    {
        RefuseWhileRunning();

        return protocol.ShuffleAsync(ct);
    }

    public Task<bool> DiscardPendingAsync(CancellationToken ct)
    {
        RefuseWhileRunning();

        return protocol.DiscardPendingAsync(ct);
    }

    public async Task<ClientJobSnapshot> ActivateAsync(PlayerId player, CancellationToken ct) =>
        await protocol.ReadPendingAsync(ct).ConfigureAwait(false) is { } pending
            ? await StartChangeAsync(pending, player, ct).ConfigureAwait(false)
            : throw new InvalidOperationException(NOTHING_WAITS);

    public async Task<ClientBuildReport> ReportBuildAsync(string revision, CancellationToken ct)
    {
        // A redeploy of what is there.
        if (string.Equals(revision, protocol.Revision, StringComparison.Ordinal))
            return ClientBuildReport.NothingToDo;

        // What the running deploy waits for, or its second word of the same build.
        if (Change is { } change && change.Revision == revision)
        {
            change.Published.TrySetResult();

            return ClientBuildReport.Changing;
        }

        var pending = await protocol.ReadPendingAsync(ct).ConfigureAwait(false);

        if (pending is null || pending.Revision != revision)
            return ClientBuildReport.OtherIds;

        await StartChangeAsync(pending, NOBODY, ct).ConfigureAwait(false);

        return ClientBuildReport.Changing;
    }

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

    public Task StartAsync(CancellationToken cancellationToken)
    {
        store.DropUnfinished();
        // Once everything runs: the server's packet ids are read as it starts.
        _started = lifetime.ApplicationStarted.Register(() =>
            RepublishStaleAsync(lifetime.ApplicationStopping)
                .LogAndForget(logger, "publish the client again for this server's packets")
        );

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
    /// update brought or dropped a packet, or the server stopped in the middle of a switch. Ids
    /// that wait go on waiting. Null when every client is as it should be.
    /// </summary>
    internal async Task<ClientJobSnapshot?> RepublishStaleAsync(CancellationToken ct)
    {
        var targets = await TargetsAsync(ct).ConfigureAwait(false);

        if (!targets.Any(x => x.PublishedAt is not null && x.Revision != protocol.Revision))
            return null;

        if (await FindReleaseAsync(null, ct).ConfigureAwait(false) is not { } live)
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
            PlanFor(live, targets) with
            {
                TakeWaiting = false,
            },
            NOBODY
        );
    }

    /// <summary>
    /// Looks at the repository, and builds and deploys what its branch is at when that is a push and
    /// the hotel deploys those; otherwise it lets the push pass, so turning that on later builds
    /// only what is pushed from then on. Null when it starts nothing.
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

        if (config.CurrentValue.DeployOnPush)
        {
            try
            {
                return await BuildAsync(config.CurrentValue.ShuffleOnRelease, NOBODY, ct)
                    .ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                if (_jobs.Running || lifetime.ApplicationStopping.IsCancellationRequested)
                    return null;

                logger.LogWarning(
                    "The push of {Commit} to {Branch} was not built: {Reason}",
                    commit,
                    repository.Branch,
                    ex.Message
                );
            }
        }

        await repositories.SawAsync(repository, commit, ct).ConfigureAwait(false);

        return null;
    }

    private ClientJob? Running =>
        _jobs.Current is { Status: HostJobStatus.Running } job ? job.Kind : null;

    private ClientIdChange? Change => Running?.Change;

    private int? Deploying => Running is { ReleaseId: > 0 } job ? job.ReleaseId : null;

    private async Task<ClientReleaseEntity> BuildReleaseAsync(
        ClientRepositoryEntity repository,
        ClientRepositoryAccess from,
        PlayerId player,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        // Seen before it is built: one that fails is not tried again by itself, nor one that takes
        // the server down with it.
        await repositories
            .SawAsync(
                repository,
                await repositories.LookAsync(repository, ct).ConfigureAwait(false),
                ct
            )
            .ConfigureAwait(false);

        var commit = await builder
            .FetchAsync(from, repository.Branch, progress, ct)
            .ConfigureAwait(false);

        // Pushed since the look, it is this build's as well.
        await repositories.SawAsync(repository, commit.Hash, ct).ConfigureAwait(false);

        return await KeepAsync(
                await builder.BuildAsync(commit, progress, ct).ConfigureAwait(false),
                ClientReleaseSource.Repository,
                player,
                repository.Branch,
                commit.Title,
                ct
            )
            .ConfigureAwait(false);
    }

    /// <summary>Makes a build that arrived a release; <paramref name="branch"/> and <paramref name="commit"/> are of one built here.</summary>
    private async Task<ClientReleaseEntity> KeepAsync(
        ClientReleaseStore.Arrived arrived,
        ClientReleaseSource source,
        PlayerId player,
        string? branch,
        string? commit,
        CancellationToken ct
    )
    {
        var release = new ClientReleaseEntity
        {
            Build = arrived.Record.Build!,
            Source = source,
            Size = arrived.Size,
            PlayerId = player.Value,
            Branch = branch,
            CommitTitle = commit is { Length: > ClientReleaseEntity.COMMIT_TITLE_MAX_LENGTH }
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
            store.Keep(arrived, release.Id);
            kept = true;
        }
        finally
        {
            if (!kept)
                store.Drop(arrived.Path);
        }

        logger.LogInformation(
            "Client release {ReleaseId} arrived: build {Build}",
            release.Id,
            release.Build
        );
        await DropOldestAsync(release.Id, ct).ConfigureAwait(false);

        return release;
    }

    private async Task<ClientJobSnapshot> StartChangeAsync(
        PacketManifest pending,
        PlayerId player,
        CancellationToken ct
    ) =>
        Start(
            $"Change to packet ids {pending.Revision}",
            // Targets of the hotel's own need a client with these ids at the same moment.
            PlanFor(
                await FindReleaseAsync(null, ct).ConfigureAwait(false),
                await TargetsAsync(ct).ConfigureAwait(false)
            ),
            player
        );

    /// <summary>What deploying the release does: to every target, and to the client built elsewhere.</summary>
    private async Task<ClientDeployPlan> PlanDeployAsync(
        ClientReleaseEntity? release,
        IReadOnlyList<ClientPublishTargetEntity> targets,
        bool shuffle,
        CancellationToken ct
    )
    {
        var changes =
            shuffle || await protocol.ReadPendingAsync(ct).ConfigureAwait(false) is not null;
        var plan = PlanFor(release, targets);

        return plan with
        {
            Shuffle = shuffle,
            // A client built elsewhere has no part in a release that changes no ids.
            CallHook = hook.Configured && (changes || plan.Release is null),
        };
    }

    private ClientDeployPlan PlanFor(
        ClientReleaseEntity? release,
        IReadOnlyList<ClientPublishTargetEntity> targets
    )
    {
        if (release is null || targets.Count == 0)
            return new ClientDeployPlan { Release = null, Targets = [] };

        if (ProblemOf(release.Id) is { } problem)
            throw new InvalidOperationException(problem);

        // Refused here rather than in the job, so a password to enter again is said at once.
        RefuseUnreadable(targets);

        return new ClientDeployPlan { Release = release, Targets = targets };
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
        Start(
            title,
            new ClientJob { ReleaseId = plan.Release?.Id ?? 0 },
            player,
            (job, progress, ct) => RunAsync(plan, job, progress, ct)
        );

    private ClientJobSnapshot Start(
        string title,
        ClientJob job,
        PlayerId player,
        Func<ClientJob, IHostJobProgress, CancellationToken, Task<string>> work
    ) => Snapshot(_jobs.Start(job, title, player.Value, (progress, ct) => work(job, progress, ct)));

    private Task<string> RunAsync(
        ClientDeployPlan plan,
        ClientJob job,
        IHostJobProgress progress,
        CancellationToken ct
    ) => run.RunAsync(plan, change => job.Change = change, progress, ct);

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

    /// <summary>The release with this id, or the live one.</summary>
    private async Task<ClientReleaseEntity?> FindReleaseAsync(int? releaseId, CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return await dbCtx
            .ClientReleases.AsNoTracking()
            .FirstOrDefaultAsync(x => releaseId == null ? x.Live : x.Id == releaseId, ct)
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

    /// <summary>Lets go of the oldest releases past the number kept, never the live one or the one that just came.</summary>
    private async Task DropOldestAsync(int arrivedId, CancellationToken ct)
    {
        var keep = Math.Max(1, config.CurrentValue.KeepReleases);
        var deploying = Deploying;
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var old = await dbCtx
            .ClientReleases.OrderByDescending(x => x.Id)
            .Skip(keep)
            .Where(x => !x.Live && x.Id != arrivedId && x.Id != deploying)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        dbCtx.ClientReleases.RemoveRange(old);
        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        foreach (var release in old)
            store.Delete(release.Id);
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
