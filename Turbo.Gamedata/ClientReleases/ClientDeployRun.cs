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
/// The server speaks new ids last, once every upload is done and each target gives out the new page.
/// </summary>
internal sealed class ClientDeployRun(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IPacketProtocol protocol,
    IGamedataHost gamedata,
    ClientReleaseStore store,
    PublishTargetAccess access,
    ClientPageCheck check,
    ClientReload reload,
    IOptionsMonitor<ClientUpdateConfig> config,
    TimeProvider time,
    ILogger<ClientDeployRun> logger
)
{
    public async Task<string> RunAsync(
        ClientDeployPlan plan,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        // Until the switch the ids drawn here are only in the build: a deploy that fails leaves
        // the hotel on its own, and the next one draws others.
        var manifest = plan.Shuffle
            ? await protocol.ShuffleAsync(ct).ConfigureAwait(false)
            : await protocol.ReadForClientAsync(ct).ConfigureAwait(false);
        var release = plan.Release;

        if (plan.Shuffle)
            progress.Log($"Shuffled: revision {manifest.Ids.Revision}");

        using var client = new StampedClient(store.Open(release.Id), manifest, ConfigurationUrl());
        var targets = new List<ClientTargetPublish>();

        try
        {
            await PrepareAsync(plan, client, targets, progress, ct).ConfigureAwait(false);

            if (plan.Shuffle)
                await WarnAsync(progress, ct).ConfigureAwait(false);

            foreach (var target in targets)
                await target.OpenAsync(ct).ConfigureAwait(false);

            ct.ThrowIfCancellationRequested();
            progress.Step("Switching", 0);
            await SwitchAsync(targets, plan.Shuffle, progress).ConfigureAwait(false);

            foreach (var target in targets)
                await target.FinishAsync(progress).ConfigureAwait(false);

            await SaveLiveAsync(release.Id, client).ConfigureAwait(false);
        }
        finally
        {
            foreach (var target in targets)
                await target.DisposeAsync().ConfigureAwait(false);
        }

        return plan.Shuffle
            ? $"Client {release.Build} is live with packet ids {client.Revision}."
            : $"Client {release.Build} is live.";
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

    private async Task WarnAsync(IHostJobProgress progress, CancellationToken ct)
    {
        var wait = TimeSpan.FromSeconds(Math.Max(0, config.CurrentValue.ReloadNoticeSeconds));

        if (wait == TimeSpan.Zero)
            return;

        progress.Step("Warning players", 0);
        await reload.WarnAsync(wait, ct).ConfigureAwait(false);
        await Task.Delay(wait, time, ct).ConfigureAwait(false);
    }

    private async Task SwitchAsync(
        IReadOnlyList<ClientTargetPublish> targets,
        bool newIds,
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
                newIds
                && !await protocol
                    .ActivatePendingAsync(CancellationToken.None)
                    .ConfigureAwait(false)
            )
                throw new InvalidOperationException("The new packet ids are gone.");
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

        if (!newIds)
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
