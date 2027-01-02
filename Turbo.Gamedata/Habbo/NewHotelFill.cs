using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Database.Context;
using Turbo.Database.Entities;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Players;

namespace Turbo.Gamedata.Habbo;

/// <summary>
/// Fills a new hotel without staff (<see cref="GamedataConfig.FillNewHotel"/>): takes in Habbo's
/// texts, product data, figure data and furniture, each only when the hotel never took any in, and
/// once a sync has the artwork, publishes it to each asset host that never had all of it. It keeps
/// nothing of its own: what the database has says what is left, so a restart goes on where it was.
/// Later updates wait for staff, as on any hotel.
/// </summary>
internal sealed class NewHotelFill(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IHabboReleaseService releases,
    IGamedataImportJobs imports,
    IAssetJobs assetJobs,
    IAssetPublishService publishing,
    IOptions<GamedataConfig> config,
    TimeProvider time,
    ILogger<NewHotelFill> logger
) : BackgroundService
{
    // The timer is no player's: what it starts is the server's own.
    private static readonly PlayerId SERVER = PlayerId.Parse(0);
    private static readonly TimeSpan LOOK_EVERY = TimeSpan.FromSeconds(10);

    private DateTimeOffset _notBefore = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.Value.FillNewHotel)
            return;

        using var timer = new PeriodicTimer(LOOK_EVERY, time);

        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            if (await StepAsync(stoppingToken).ConfigureAwait(false))
                return;
    }

    /// <summary>
    /// Starts what is next, unless something still runs; true once the hotel has everything. What
    /// failed is tried again after <see cref="GamedataConfig.ReleaseCheckMinutes"/>.
    /// </summary>
    internal async Task<bool> StepAsync(CancellationToken ct)
    {
        if (time.GetUtcNow() < _notBefore)
            return false;

        try
        {
            return await TakeInAsync(ct).ConfigureAwait(false)
                && await PublishAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Filling the new hotel failed; it is tried again later");
            _notBefore = time.GetUtcNow() + Retry;

            return false;
        }
    }

    private TimeSpan Retry => TimeSpan.FromMinutes(Math.Max(1, config.Value.ReleaseCheckMinutes));

    /// <summary>Whether the hotel has had each of Habbo's files; starts the first it hasn't, the quick ones first.</summary>
    private async Task<bool> TakeInAsync(CancellationToken ct)
    {
        switch (imports.Current)
        {
            case { Phase: GamedataImportPhase.Files or GamedataImportPhase.Import }:
            case { Phase: GamedataImportPhase.Failed, FinishedAt: { } failedAt }
                when time.GetUtcNow().UtcDateTime - failedAt < Retry:
                return false;
        }

        if (
            !await HasAsync<HabboTextVersionEntity, HabboTextEntity>(
                    GamedataRecordType.HabboText,
                    ct
                )
                .ConfigureAwait(false)
        )
        {
            if (await releases.GetLatestTextsAsync(ct).ConfigureAwait(false) is { } texts)
                await imports.StartTextsAsync(texts.Id, SERVER, ct).ConfigureAwait(false);

            return false;
        }

        if (
            !await HasAsync<HabboProductVersionEntity, HabboProductEntity>(
                    GamedataRecordType.HabboProduct,
                    ct
                )
                .ConfigureAwait(false)
        )
        {
            if (await releases.GetLatestProductsAsync(ct).ConfigureAwait(false) is { } products)
                await imports.StartProductsAsync(products.Id, SERVER, ct).ConfigureAwait(false);

            return false;
        }

        if (
            !await HasAsync<HabboFigureVersionEntity, HabboFigureEntity>(
                    GamedataRecordType.HabboFigure,
                    ct
                )
                .ConfigureAwait(false)
        )
        {
            if (await releases.GetLatestFiguresAsync(ct).ConfigureAwait(false) is { } figures)
                await imports.StartFiguresAsync(figures.Id, SERVER, ct).ConfigureAwait(false);

            return false;
        }

        if (
            !await HasAsync<HabboReleaseEntity, HabboFurnitureEntity>(
                    GamedataRecordType.HabboFurniture,
                    ct
                )
                .ConfigureAwait(false)
        )
        {
            if (await releases.GetLatestAsync(ct).ConfigureAwait(false) is { } furniture)
                await imports.StartAsync(furniture.Id, [], SERVER, ct).ConfigureAwait(false);

            return false;
        }

        return true;
    }

    /// <summary>
    /// Whether a version was ever taken in: one says so, or Habbo's records of it are here, which
    /// they still are when that version is no longer kept, or the history says so, which is all
    /// that does once staff rolled the import back and that version went too.
    /// </summary>
    private async Task<bool> HasAsync<TVersion, TRecord>(
        GamedataRecordType type,
        CancellationToken ct
    )
        where TVersion : TurboEntity, IHabboVersionEntity
        where TRecord : TurboEntity
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return await dbCtx
                .Set<TVersion>()
                .AnyAsync(x => x.ImportedAt != null, ct)
                .ConfigureAwait(false)
            || await dbCtx.Set<TRecord>().AnyAsync(ct).ConfigureAwait(false)
            || await dbCtx.GamedataChangeSets.Touching([type]).AnyAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether every asset host has had a publish that sent everything; starts one to the first that
    /// hasn't, right after a sync that finished. When it fails, or the server stops, the next sync is
    /// followed by another, which sends the rest.
    /// </summary>
    private async Task<bool> PublishAsync(CancellationToken ct)
    {
        foreach (var target in await publishing.ListTargetsAsync(ct).ConfigureAwait(false))
        {
            var history = await publishing.GetHistoryAsync(target.Id, ct).ConfigureAwait(false);

            if (
                history is null
                || history.Any(x => x is { DryRun: false, Error: null, FinishedAt: not null })
            )
                continue;

            if (assetJobs.Current is { Kind: AssetJobKind.Sync, Status: AssetJobStatus.Done })
                await publishing
                    .PublishAsync(target.Id, dryRun: false, deleteRemoved: false, SERVER, ct)
                    .ConfigureAwait(false);

            return false;
        }

        logger.LogInformation(
            "The new hotel has Habbo's furniture, clothing, texts and artwork; updates wait in the admin panel from now on"
        );

        return true;
    }
}
