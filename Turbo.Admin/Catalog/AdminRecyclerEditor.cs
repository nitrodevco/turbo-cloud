using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Content;
using Turbo.Database.Context;
using Turbo.Database.Entities.Catalog;
using Turbo.Primitives.Catalog.Providers;
using Turbo.Primitives.Furniture.Providers;

namespace Turbo.Admin.Catalog;

/// <summary>
/// The recycler's prize table as staff and plugins fill it: its levels, each with the odds a
/// recycle gives a prize of it, and the furni of each level. The server keeps the table in
/// <see cref="IRecyclerPrizeProvider"/>, which each change reloads, so the next recycle draws
/// from it. A prize is kept by its level's number and the furni's classname whether or not the
/// table has that level and the hotel that furni: the provider leaves it out until both are
/// there, so a plugin's prizes may come before the level or the furni they are of.
/// </summary>
public sealed class AdminRecyclerEditor(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IRecyclerPrizeProvider prizes,
    IFurnitureDefinitionProvider definitions,
    ILogger<AdminRecyclerEditor> logger
)
{
    /// <summary>
    /// The highest level: the client has a star for eight
    /// (<c>RecyclerPrizesCatalogWidget.STAR_LEVELS</c>) and draws a level past them without one.
    /// </summary>
    public const int LEVEL_MAX = 8;

    public async Task<RecyclerTableResponse> ListAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var levels = await dbCtx
            .RecyclerLevels.AsNoTracking()
            .OrderBy(x => x.Level)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var all = await dbCtx
            .RecyclerPrizes.AsNoTracking()
            .OrderBy(x => x.Level)
            .ThenBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var byLevel = all.ToLookup(x => x.Level);
        var numbers = levels.Select(x => x.Level).ToHashSet();

        return new RecyclerTableResponse(
            [
                .. levels.Select(level => new RecyclerLevelItem(
                    level.Id,
                    level.Level,
                    level.Odds,
                    [.. byLevel[level.Level].Select(Item)]
                )),
            ],
            [.. all.Where(x => !numbers.Contains(x.Level)).Select(Item)]
        );

        RecyclerPrizeItem Item(RecyclerPrizeEntity prize)
        {
            var definition = definitions.TryGetDefinitionByName(prize.Furni);

            return new RecyclerPrizeItem(
                prize.Id,
                prize.Level,
                prize.Furni,
                definition is not null,
                definition?.DisplayName
            );
        }
    }

    /// <summary>
    /// Adds a level (row id 0) or changes one's odds; its id. Refused, with why, for a number
    /// the client has no level for or another level has, odds under one, or a change of number.
    /// </summary>
    public async Task<int> SaveLevelAsync(
        int id,
        RecyclerLevelRequest request,
        string actor,
        CancellationToken ct
    ) =>
        (await SaveLevelsAsync([new(id, request)], actor, dryRun: false, ct).ConfigureAwait(false))[
            0
        ]
            .Require();

    /// <summary>
    /// Adds or changes several levels at once, each checked as <see cref="SaveLevelAsync"/>
    /// checks one: a refused one is left out with why and the rest are saved together. On a dry
    /// run nothing is saved.
    /// </summary>
    public async Task<ImmutableArray<BatchSaved>> SaveLevelsAsync(
        IReadOnlyList<BatchSave<RecyclerLevelRequest>> items,
        string actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        // Every level: a number is one level's, whichever row asks.
        var all = await dbCtx.RecyclerLevels.ToListAsync(ct).ConfigureAwait(false);

        var saved = await BatchSaves
            .SaveAsync(
                dbCtx,
                items,
                item =>
                {
                    var request = item.Request;

                    if (
                        request.Level is not (>= 1 and <= LEVEL_MAX)
                        || request.Level is not { } level
                    )
                        throw new ArgumentException(
                            $"A level is numbered 1 to {LEVEL_MAX}: the client has no star past that."
                        );

                    if (request.Odds is not >= 1 || request.Odds is not { } odds)
                        throw new ArgumentException(
                            "A level's odds are one recycle in how many: 1 or more."
                        );

                    var row =
                        item.Id == 0
                            ? null
                            : all.FirstOrDefault(x => x.Id == item.Id)
                                ?? throw new ArgumentException(
                                    $"There is no level with the id {item.Id}."
                                );

                    // Its prizes are kept under its number, so a level that changed it would leave them behind.
                    if (row is not null && row.Level != level)
                        throw new ArgumentException(
                            $"Level {row.Level} keeps its number; add level {level} instead."
                        );

                    if (row is null && all.Any(x => x.Level == level))
                        throw new ArgumentException($"There is a level {level} already.");

                    if (row is null)
                    {
                        row = new RecyclerLevelEntity { Level = level, Odds = odds };
                        dbCtx.RecyclerLevels.Add(row);
                        all.Add(row);
                    }

                    row.Odds = odds;

                    return row;
                },
                x => x.Id,
                dryRun,
                ct
            )
            .ConfigureAwait(false);

        if (dryRun || !saved.Any(x => x.Done))
            return saved;

        await prizes.ReloadAsync(ct).ConfigureAwait(false);

        foreach (var row in all.Where(x => saved.Any(done => done.Done && done.Id == x.Id)))
            logger.LogInformation(
                "{Actor} saved the recycler's level {Level} (one in {Odds})",
                actor,
                row.Level,
                row.Odds
            );

        return saved;
    }

    /// <summary>Deletes a level with its prizes; false when there is none.</summary>
    public async Task<bool> DeleteLevelAsync(int id, string actor, CancellationToken ct) =>
        !(
            await DeleteLevelsAsync([id], actor, withPrizes: true, dryRun: false, ct)
                .ConfigureAwait(false)
        )[0].Gone;

    /// <summary>
    /// Deletes several levels at once. With <paramref name="withPrizes"/> each goes with its
    /// prizes, as staff delete one; without, its prizes stay under its number and are given
    /// again once the table has that level, so a plugin taking back the level it gave never
    /// takes prizes that are not its own. On a dry run none is deleted.
    /// </summary>
    public async Task<ImmutableArray<BatchSaved>> DeleteLevelsAsync(
        IReadOnlyList<int> ids,
        string actor,
        bool withPrizes,
        bool dryRun,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await dbCtx
            .RecyclerLevels.Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct)
            .ConfigureAwait(false);
        var numbers = rows.Values.Select(x => x.Level).ToList();
        var theirs = withPrizes
            ? await dbCtx
                .RecyclerPrizes.Where(x => numbers.Contains(x.Level))
                .ToListAsync(ct)
                .ConfigureAwait(false)
            : [];

        // Staged with the levels, so a level and its prizes go in the one save or not at all.
        dbCtx.RecyclerPrizes.RemoveRange(theirs);

        var removed = await BatchSaves
            .RemoveAsync(dbCtx, ids, rows, _ => null, dryRun, ct)
            .ConfigureAwait(false);

        if (dryRun || !removed.Any(x => x.Done))
            return removed;

        await prizes.ReloadAsync(ct).ConfigureAwait(false);

        foreach (var gone in removed.Where(x => x.Done))
            logger.LogInformation(
                "{Actor} deleted the recycler's level {Level} with {Prizes} prizes",
                actor,
                rows[gone.Id].Level,
                theirs.Count(x => x.Level == rows[gone.Id].Level)
            );

        return removed;
    }

    /// <summary>
    /// Adds a prize to a level (row id 0) or changes one; its id. Refused, with why, for a level
    /// number the client has no level for, no classname, or a furni that is a prize of that
    /// level already. The level need not be in the table yet, nor the furni in the hotel.
    /// </summary>
    public async Task<int> SavePrizeAsync(
        int id,
        RecyclerPrizeRequest request,
        string actor,
        CancellationToken ct
    ) =>
        (await SavePrizesAsync([new(id, request)], actor, dryRun: false, ct).ConfigureAwait(false))[
            0
        ]
            .Require();

    /// <summary>
    /// Adds or changes several prizes at once, each checked as <see cref="SavePrizeAsync"/>
    /// checks one: a refused one is left out with why and the rest are saved together. On a dry
    /// run nothing is saved.
    /// </summary>
    public async Task<ImmutableArray<BatchSaved>> SavePrizesAsync(
        IReadOnlyList<BatchSave<RecyclerPrizeRequest>> items,
        string actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        // Every prize: a furni is a prize of a level once, whichever row asks.
        var all = await dbCtx.RecyclerPrizes.ToListAsync(ct).ConfigureAwait(false);

        var saved = await BatchSaves
            .SaveAsync(
                dbCtx,
                items,
                item =>
                {
                    var request = item.Request;
                    var furni = (request.Furni ?? string.Empty).Trim();

                    if (furni.Length is 0 or > RecyclerPrizeEntity.FURNI_MAX_LENGTH)
                        throw new ArgumentException(
                            $"A prize is a furni's classname, {RecyclerPrizeEntity.FURNI_MAX_LENGTH} characters at most."
                        );

                    if (
                        request.Level is not (>= 1 and <= LEVEL_MAX)
                        || request.Level is not { } level
                    )
                        throw new ArgumentException(
                            $"A prize is of a level numbered 1 to {LEVEL_MAX}."
                        );

                    var row =
                        item.Id == 0
                            ? null
                            : all.FirstOrDefault(x => x.Id == item.Id)
                                ?? throw new ArgumentException(
                                    $"There is no prize with the id {item.Id}."
                                );

                    // The table's index reads names as the database compares them, case aside.
                    if (
                        all.Any(x =>
                            !ReferenceEquals(x, row)
                            && x.Level == level
                            && string.Equals(x.Furni, furni, StringComparison.OrdinalIgnoreCase)
                        )
                    )
                        throw new ArgumentException(
                            $"{furni} is a prize of level {level} already."
                        );

                    if (row is null)
                    {
                        row = new RecyclerPrizeEntity { Level = level, Furni = furni };
                        dbCtx.RecyclerPrizes.Add(row);
                        all.Add(row);
                    }

                    row.Level = level;
                    row.Furni = furni;

                    return row;
                },
                x => x.Id,
                dryRun,
                ct
            )
            .ConfigureAwait(false);

        if (dryRun || !saved.Any(x => x.Done))
            return saved;

        await prizes.ReloadAsync(ct).ConfigureAwait(false);

        foreach (var row in all.Where(x => saved.Any(done => done.Done && done.Id == x.Id)))
            logger.LogInformation(
                "{Actor} saved the recycler prize {Furni} of level {Level}",
                actor,
                row.Furni,
                row.Level
            );

        return saved;
    }

    /// <summary>Deletes a prize; false when there is none.</summary>
    public async Task<bool> DeletePrizeAsync(int id, string actor, CancellationToken ct) =>
        !(await DeletePrizesAsync([id], actor, dryRun: false, ct).ConfigureAwait(false))[0].Gone;

    /// <summary>Deletes several prizes at once; on a dry run none is deleted.</summary>
    public async Task<ImmutableArray<BatchSaved>> DeletePrizesAsync(
        IReadOnlyList<int> ids,
        string actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await dbCtx
            .RecyclerPrizes.Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct)
            .ConfigureAwait(false);

        var removed = await BatchSaves
            .RemoveAsync(dbCtx, ids, rows, _ => null, dryRun, ct)
            .ConfigureAwait(false);

        if (dryRun || !removed.Any(x => x.Done))
            return removed;

        await prizes.ReloadAsync(ct).ConfigureAwait(false);

        foreach (var gone in removed.Where(x => x.Done))
            logger.LogInformation(
                "{Actor} deleted the recycler prize {Furni} of level {Level}",
                actor,
                rows[gone.Id].Furni,
                rows[gone.Id].Level
            );

        return removed;
    }
}
