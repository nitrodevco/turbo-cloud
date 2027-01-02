using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Database.Context;
using Turbo.Gamedata.Configuration;

namespace Turbo.Gamedata.History;

/// <summary>
/// Keeps the gamedata history bounded: as the server starts, and once a day after that, the change
/// sets older than <see cref="GamedataConfig.HistoryDetailDays"/> lose the rows they changed, which
/// a hotel's first import alone has hundreds of thousands of. The set itself stays, with how many
/// there were and of what types.
/// </summary>
internal sealed class GamedataHistoryCleanup(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IOptionsMonitor<GamedataConfig> config,
    GamedataWriteLock writes,
    TimeProvider time,
    ILogger<GamedataHistoryCleanup> logger
) : BackgroundService
{
    private static readonly TimeSpan EVERY = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(EVERY, time);

        try
        {
            do
            {
                try
                {
                    await RunAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(
                        ex,
                        "Deleting old gamedata change details failed; trying again in a day"
                    );
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping.
        }
    }

    /// <summary>Deletes the changes of every set past its time; how many went.</summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var days = config.CurrentValue.HistoryDetailDays;

        if (days <= 0)
            return 0;

        var before = time.GetUtcNow().UtcDateTime.AddDays(-days);
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var expired = await dbCtx
            .GamedataChangeSets.Where(x =>
                x.CreatedAt < before && x.TrimmedChangeCount == null && x.Changes!.Any()
            )
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var deleted = 0;

        // A set at a time, so an import or an edit waits for one at most.
        foreach (var id in expired)
            deleted += await writes
                .RunAsync(() => TrimAsync(dbCtx, id, ct), ct)
                .ConfigureAwait(false);

        if (deleted > 0)
            logger.LogInformation(
                "Deleted the {Count} changes of {Sets} gamedata change sets older than {Days} days",
                deleted,
                expired.Count,
                days
            );

        return deleted;
    }

    /// <summary>
    /// The set says what it had and loses it, both or neither. Nothing when another server did it
    /// first.
    /// </summary>
    private static async Task<int> TrimAsync(TurboDbContext dbCtx, int id, CancellationToken ct)
    {
        var tx = await dbCtx.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        await using var txScope = tx.ConfigureAwait(false);

        var changes = dbCtx.GamedataChanges.Where(x => x.ChangeSetEntityId == id);
        var counts = await changes
            .GroupBy(x => x.RecordType)
            .Select(x => new { Type = x.Key, Count = x.Count() })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var count = counts.Sum(x => x.Count);
        var types = GamedataChangeSets.BitsOf(counts.Select(x => x.Type));
        var marked = await dbCtx
            .GamedataChangeSets.Where(x => x.Id == id && x.TrimmedChangeCount == null)
            .ExecuteUpdateAsync(
                x =>
                    x.SetProperty(s => s.TrimmedChangeCount, count)
                        .SetProperty(s => s.TrimmedRecordTypes, types),
                ct
            )
            .ConfigureAwait(false);

        if (marked == 0)
            return 0;

        await changes.ExecuteDeleteAsync(ct).ConfigureAwait(false);
        await tx.CommitAsync(ct).ConfigureAwait(false);

        return count;
    }
}
