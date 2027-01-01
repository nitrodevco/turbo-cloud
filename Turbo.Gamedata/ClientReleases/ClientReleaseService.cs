using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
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
/// <see cref="IClientReleaseService"/>: releases in <c>client_releases</c>, the live one and one
/// that waits with their zips in a folder (<see cref="ClientReleaseStore"/>), and one job at a time
/// that changes the client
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

    private const string NO_REPOSITORY =
        "There is no repository to build the client from. Set one first.";

    /// <summary>The setting a made token is saved as.</summary>
    private const string BUILD_TOKEN_PATH =
        $"{ClientUpdateConfig.SECTION_NAME}:{nameof(ClientUpdateConfig.BuildToken)}";

    /// <summary>The setting building a chosen commit turns off.</summary>
    private const string DEPLOY_ON_PUSH_PATH =
        $"{ClientUpdateConfig.SECTION_NAME}:{nameof(ClientUpdateConfig.DeployOnPush)}";

    /// <summary>How many of a branch's commits staff are shown to choose from; an older one is named by its hash.</summary>
    private const int COMMITS_LISTED = 30;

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

        await SaveSettingAsync(BUILD_TOKEN_PATH, token, player, ct).ConfigureAwait(false);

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

        // One the server built that is not published is the running job's, and goes with it.
        var rows = await dbCtx
            .ClientReleases.AsNoTracking()
            .Where(x => x.PublishedAt != null || x.Source != ClientReleaseSource.Repository)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return
        [
            .. rows.OrderBy(x => x.PublishedAt is not null)
                .ThenByDescending(x => x.PublishedAt)
                .ThenByDescending(x => x.Id)
                .Select(x => x.ToSnapshot(HasFiles(x) ? ProblemOf(x.Id) : null)),
        ];
    }

    public async Task<ClientReleaseSnapshot> AddReleaseAsync(Stream zip, CancellationToken ct)
    {
        var arrived = await store.TakeAsync(zip, ct).ConfigureAwait(false);
        var release = await KeepAsync(arrived, ClientReleaseSource.Build, NOBODY, null, null, ct)
            .ConfigureAwait(false);
        var deploying = Deploying;

        await DropAsync(
                x =>
                    x.PublishedAt == null
                    && x.Source != ClientReleaseSource.Repository
                    && x.Id != release.Id
                    && x.Id != deploying,
                ct
            )
            .ConfigureAwait(false);

        return release.ToSnapshot(arrived.Record.ProblemWith(protocol.Manifest));
    }

    public async Task<bool> DeleteReleaseAsync(int releaseId, CancellationToken ct)
    {
        if (await FindReleaseAsync(releaseId, ct).ConfigureAwait(false) is not { } release)
            return false;

        if (release.PublishedAt is not null)
            throw new InvalidOperationException(
                "That release was live. It stays in the list until newer ones take its place."
            );

        if (Deploying == releaseId)
            throw new InvalidOperationException("That release is being deployed; stop that first.");

        await DropAsync(x => x.Id == releaseId, ct).ConfigureAwait(false);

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

        if (release is not null && !HasFiles(release))
            throw new InvalidOperationException(
                "Only the live release's files are kept. Build that one from its commit again."
            );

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
        bool shuffle,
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

                    return await DeployBuiltAsync(release, shuffle, job, progress, token)
                        .ConfigureAwait(false);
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
                return await BuildAsync(null, config.CurrentValue.ShuffleOnRelease, NOBODY, ct)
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

        return release;
    }

    /// <summary>Publishes what the server just built; one that does not go live is not kept.</summary>
    private async Task<string> DeployBuiltAsync(
        ClientReleaseEntity release,
        bool shuffle,
        ClientJob job,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        try
        {
            var plan = await PlanDeployAsync(
                    release,
                    await TargetsAsync(ct).ConfigureAwait(false),
                    shuffle,
                    ct
                )
                .ConfigureAwait(false);

            return await RunAsync(plan, job, progress, ct).ConfigureAwait(false);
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

    private async Task<string> RunAsync(
        ClientDeployPlan plan,
        ClientJob job,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        var outcome = await run.RunAsync(plan, change => job.Change = change, progress, ct)
            .ConfigureAwait(false);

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

    /// <summary>Whether the release's files are here: it is live, or waits to be.</summary>
    private static bool HasFiles(ClientReleaseEntity release) =>
        release.Live || release.PublishedAt is null;

    /// <summary>
    /// What a server that stopped left: a build it was making a release of. And the files of the
    /// releases before the live one, which a server from before kept.
    /// </summary>
    internal async Task TidyAsync(CancellationToken ct)
    {
        var deploying = Deploying;

        await DropAsync(
                x =>
                    x.PublishedAt == null
                    && x.Source == ClientReleaseSource.Repository
                    && x.Id != deploying,
                ct
            )
            .ConfigureAwait(false);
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

    /// <summary>Turns auto deploy off, and says so or why it stays on.</summary>
    private async Task<string> StopDeployingPushesAsync(PlayerId player, CancellationToken ct)
    {
        try
        {
            await SaveSettingAsync(DEPLOY_ON_PUSH_PATH, false, player, ct).ConfigureAwait(false);

            return "Auto deploy was turned off: the next push would replace this commit.";
        }
        catch (InvalidOperationException ex)
        {
            logger.LogWarning(ex, "Auto deploy could not be turned off for a chosen commit");

            return $"Auto deploy is still on, and the next push replaces this commit. {ex.Message}";
        }
    }

    /// <summary>Saves one of the hotel's settings; refused in words while the environment sets it.</summary>
    private async Task SaveSettingAsync<T>(
        string path,
        T value,
        PlayerId player,
        CancellationToken ct
    )
    {
        try
        {
            await settings
                .SaveAsync(path, JsonSerializer.Serialize(value), player, ct)
                .ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            throw new InvalidOperationException(ex.Message, ex);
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
