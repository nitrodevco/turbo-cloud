using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Database.Context;
using Turbo.Gamedata.Assets.Publishing;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Runtime.Jobs;

namespace Turbo.Gamedata.ClientReleases;

/// <summary>
/// Carries out a <see cref="ClientDeployPlan"/>. Everything that can fail or take long comes before
/// anyone notices: the new files are at every target, and can be loaded there, before players are
/// warned. The switch itself is whole: every target and the server's own ids change, or none does.
/// </summary>
internal sealed class ClientDeployRun(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IPacketProtocol protocol,
    IGamedataHost gamedata,
    ClientReleaseStore store,
    PublishTargetAccess access,
    ClientPageCheck check,
    ClientBuildHook hook,
    ClientReload reload,
    IOptionsMonitor<ClientUpdateConfig> config,
    TimeProvider time,
    ILogger<ClientDeployRun> logger
)
{
    /// <summary>Runs it; <paramref name="changing"/> is told of the change to other ids, when it makes one.</summary>
    public async Task<string> RunAsync(
        ClientDeployPlan plan,
        Action<ClientIdChange> changing,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        if (plan.Shuffle)
        {
            var shuffled = await protocol.ShuffleAsync(ct).ConfigureAwait(false);
            progress.Log($"Shuffled: revision {shuffled.Revision}");
        }

        var manifest = await protocol
            .ReadForClientAsync(plan.TakeWaiting, ct)
            .ConfigureAwait(false);
        var change = string.Equals(
            manifest.Ids.Revision,
            protocol.Revision,
            StringComparison.Ordinal
        )
            ? null
            : new ClientIdChange(manifest.Ids.Revision);

        if (change is not null)
            changing(change);

        var targets = new List<ClientTargetPublish>();

        try
        {
            using var client = plan.Release is { } release
                ? new StampedClient(store.Open(release.Id), manifest, ConfigurationUrl())
                : null;

            if (client is not null)
                await PrepareAsync(plan, client, targets, progress, ct).ConfigureAwait(false);

            if (plan.CallHook)
                await BuildElsewhereAsync(change, progress, ct).ConfigureAwait(false);

            if (change is not null)
                await WarnAsync(change, progress, ct).ConfigureAwait(false);

            foreach (var target in targets)
                await target.OpenAsync(ct).ConfigureAwait(false);

            ct.ThrowIfCancellationRequested();
            progress.Step("Switching", 0);
            await SwitchAsync(targets, change, progress).ConfigureAwait(false);

            foreach (var target in targets)
                await target.FinishAsync(progress).ConfigureAwait(false);

            if (client is not null)
                await SaveLiveAsync(plan.Release!.Id, client).ConfigureAwait(false);
        }
        finally
        {
            foreach (var target in targets)
                await target.DisposeAsync().ConfigureAwait(false);
        }

        return (plan.Release, change) switch
        {
            ({ } published, null) => $"Client {published.Build} is live.",
            ({ } published, _) =>
                $"Client {published.Build} is live with packet ids {change.Revision}.",
            (null, null) => "The client's host was asked to build it.",
            (null, _) => $"The hotel speaks packet ids {change.Revision}.",
        };
    }

    private async Task PrepareAsync(
        ClientDeployPlan plan,
        StampedClient client,
        List<ClientTargetPublish> targets,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        var keep = TimeSpan.FromDays(Math.Max(0, config.CurrentValue.KeepOldFilesDays));

        if (string.IsNullOrWhiteSpace(gamedata.PublicUrl))
            progress.Log(
                "Turbo:Gamedata:PublicUrl is empty, so the client looks for the hotel's configuration at /gamedata on its own address."
            );

        foreach (var target in plan.Targets)
            targets.Add(
                new ClientTargetPublish(
                    dbCtxFactory,
                    access,
                    check,
                    time,
                    logger,
                    target,
                    access.PasswordOf(target),
                    access.PurgeOf(target),
                    keep
                )
            );

        foreach (var target in targets)
            await target.PrepareAsync(client, progress, ct).ConfigureAwait(false);

        progress.Step("Checking the new files", targets.Count);

        foreach (var target in targets)
        {
            await target.CheckSentAsync(ct).ConfigureAwait(false);
            progress.Advance();
        }
    }

    private async Task BuildElsewhereAsync(
        ClientIdChange? change,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        progress.Step("Calling the build hook", 0);
        await hook.CallAsync(ct).ConfigureAwait(false);

        // With the ids spoken now, that client is players' whenever it is done.
        if (change is null)
            return;

        var minutes = Math.Max(1, config.CurrentValue.DeployReportMinutes);

        progress.Phase("Waiting for the hook's build to be published");

        try
        {
            await change
                .Published.Task.WaitAsync(TimeSpan.FromMinutes(minutes), time, ct)
                .ConfigureAwait(false);
        }
        catch (TimeoutException ex)
        {
            throw new InvalidOperationException(
                $"The build the hook started did not say within {minutes} minutes that it is published. The packet ids still wait.",
                ex
            );
        }

        progress.Log("The hook's build is published");
    }

    private async Task WarnAsync(
        ClientIdChange change,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        var wait = TimeSpan.FromSeconds(Math.Max(0, config.CurrentValue.ReloadNoticeSeconds));

        change.ActivatesAtUtc = time.GetUtcNow().UtcDateTime + wait;

        if (wait == TimeSpan.Zero)
            return;

        progress.Step("Warning players", 0);

        try
        {
            await reload.WarnAsync(wait, ct).ConfigureAwait(false);
            await Task.Delay(wait, time, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            change.ActivatesAtUtc = null;

            throw;
        }
    }

    private async Task SwitchAsync(
        IReadOnlyList<ClientTargetPublish> targets,
        ClientIdChange? change,
        IHostJobProgress progress
    )
    {
        var switched = new List<ClientTargetPublish>();

        try
        {
            foreach (var target in targets)
            {
                switched.Add(target);
                await target.SwitchAsync().ConfigureAwait(false);
            }

            foreach (var target in targets)
                await target.CheckSwitchedAsync(progress).ConfigureAwait(false);

            if (
                change is not null
                && !await protocol
                    .ActivatePendingAsync(CancellationToken.None)
                    .ConfigureAwait(false)
            )
                throw new InvalidOperationException("The packet ids no longer wait.");
        }
        catch (Exception ex)
        {
            foreach (var target in switched)
                await target.PutBackAsync(progress).ConfigureAwait(false);

            throw new InvalidOperationException(
                $"{ex.Message} Nothing was changed for players.",
                ex
            );
        }

        if (change is null)
            return;

        logger.LogWarning(
            "The server speaks revision {Revision} now; every connection is closed for its client to load again",
            protocol.Revision
        );
        await reload.CloseEveryoneAsync().ConfigureAwait(false);
    }

    private async Task SaveLiveAsync(int releaseId, StampedClient client)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var dbCtx = await dbCtxFactory
            .CreateDbContextAsync(CancellationToken.None)
            .ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await dbCtx
            .ClientReleases.Where(x => x.Live || x.Id == releaseId)
            .ToListAsync(CancellationToken.None)
            .ConfigureAwait(false);

        foreach (var row in rows)
        {
            row.Live = row.Id == releaseId;

            if (!row.Live)
                continue;

            row.PublishedAt = now;
            row.Revision = client.Revision;
            row.Encrypted = client.Encrypted;
        }

        await dbCtx.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Where the client loads the hotel's external variables, its configuration, from.</summary>
    private string ConfigurationUrl() =>
        $"{GamedataFiles.RootOf(gamedata.PublicUrl)}/{GamedataFiles.EXTERNAL_VARIABLES}/0";
}
