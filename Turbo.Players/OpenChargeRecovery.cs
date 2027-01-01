using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Context;
using Turbo.Database.Entities.Players;
using Turbo.Database.Extensions;
using Turbo.Players.Configuration;
using Turbo.Primitives.Orleans;

namespace Turbo.Players;

/// <summary>
/// Settles the purchases the server did not finish, because it stopped or the database failed in
/// between (docs/purchases.md): the price goes back when nothing was handed over, and what is
/// still owed is handed over when part of it was. The open charge is the queue, so a restart
/// loses nothing, and what closes it is a transaction, so a purchase still under way is safe
/// from a refund here.
/// </summary>
internal sealed class OpenChargeRecovery(
    IDbContextFactory<TurboDbContext> database,
    IGrainFactory grains,
    IOptions<PlayerConfig> config,
    TimeProvider time,
    ILogger<OpenChargeRecovery> logger
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(Math.Max(1, config.Value.OpenChargeRecoveryIntervalSeconds))
        );

        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                await RecoverAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to read the purchases that were not finished");
            }
        }
    }

    internal async Task RecoverAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var before = now.AddSeconds(-Math.Max(1, config.Value.OpenChargeRecoveryDelaySeconds));

        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var open = await db
            .OpenCharges.AsNoTracking()
            .Where(x => x.AttemptedAt <= before)
            .OrderBy(x => x.AttemptedAt)
            .ThenBy(x => x.OperationId)
            .Take(Math.Max(1, config.Value.OpenChargeRecoveryBatchSize))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        if (open.Count == 0)
            return;

        // First, so one that cannot be settled waits its turn again and does not starve the rest.
        var operations = open.Select(x => x.OperationId).ToArray();

        await db
            .OpenCharges.Where(x => operations.Contains(x.OperationId))
            .ExecuteUpdateAsync(x => x.SetProperty(c => c.AttemptedAt, now), ct)
            .ConfigureAwait(false);

        await Task.WhenAll(open.GroupBy(x => x.PlayerEntityId).Select(x => SettleAsync([.. x], ct)))
            .ConfigureAwait(false);
    }

    /// <summary>One player's, one after the other: they all go through the same grains.</summary>
    private async Task SettleAsync(List<OpenChargeEntity> rows, CancellationToken ct)
    {
        foreach (var row in rows)
        {
            try
            {
                // Inside the try: one row that cannot be read is no reason to skip the others.
                var charge = row.ToSnapshot();

                if (charge.HandedOver == 0)
                    await grains
                        .GetPlayerWalletGrain(charge.PlayerId)
                        .RefundChargeAsync(charge.Cause, ct)
                        .ConfigureAwait(false);
                else
                    await grains
                        .GetCatalogPurchaseGrain(charge.PlayerId)
                        .ResumePurchaseAsync(charge.Cause.OperationId, ct)
                        .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Could not settle what player {PlayerId} was charged for {Cause} {CauseRef} (operation {OperationId}); will retry",
                    row.PlayerEntityId,
                    row.Cause,
                    row.CauseRef,
                    row.OperationId
                );
            }
        }
    }
}
