using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Admin.Api.Contracts;
using Turbo.Database.Context;
using Turbo.Database.Entities.Catalog;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Players.Wallet;

namespace Turbo.Admin.Content;

/// <summary>
/// The hotel's currency types as staff manage them: credits, and each kind of activity points
/// (duckets, diamonds, a seasonal currency) the client shows by its number. The server keeps them
/// in <see cref="ICurrencyTypeProvider"/>, which each change reloads, so wallets, vouchers and
/// <c>:give</c> use it at once. What a currency is (its type and activity point number) is what
/// players' balances, the catalog's prices, vouchers and achievements' rewards are kept in, so
/// it can't change while any of those use it, and a currency in use is turned off rather than
/// deleted.
/// </summary>
public sealed partial class AdminCurrencyEditor(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    ICurrencyTypeProvider currencies,
    IAchievementCatalog achievements,
    ILogger<AdminCurrencyEditor> logger
)
{
    public const int NAME_MAX_LENGTH = 32;

    /// <summary>The highest activity point number the client is sent; it reads it as an int.</summary>
    public const int ACTIVITY_POINT_TYPE_MAX = 1000;

    public async Task<CurrencyListResponse> ListAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await dbCtx
            .CurrencyTypes.AsNoTracking()
            .OrderBy(x => x.CurrencyType)
            .ThenBy(x => x.ActivityPointType)
            .ThenBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var holders = await dbCtx
            .PlayerCurrencies.AsNoTracking()
            .GroupBy(x => x.CurrencyTypeEntityId)
            .Select(x => new { x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct)
            .ConfigureAwait(false);
        var offers = await dbCtx
            .CatalogOffers.AsNoTracking()
            .Where(x => x.CurrencyTypeId != null)
            .GroupBy(x => x.CurrencyTypeId!.Value)
            .Select(x => new { x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct)
            .ConfigureAwait(false);
        var vouchers = await dbCtx
            .Vouchers.AsNoTracking()
            .Where(x => x.CurrencyTypeEntityId != null)
            .GroupBy(x => x.CurrencyTypeEntityId!.Value)
            .Select(x => new { x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct)
            .ConfigureAwait(false);

        return new CurrencyListResponse([
            .. rows.Select(x => new CurrencyItem(
                x.Id,
                x.Name ?? string.Empty,
                CurrencyKeys.NameOf(x.CurrencyType),
                x.ActivityPointType,
                x.Enabled,
                holders.GetValueOrDefault(x.Id),
                offers.GetValueOrDefault(x.Id),
                vouchers.GetValueOrDefault(x.Id)
            )),
        ]);
    }

    /// <summary>
    /// Adds a currency (row id 0) or changes one; its id. Refused, with why, for a name that can't
    /// be typed after <c>:give</c> or is taken, a kind another currency is, a change of kind while
    /// it is in use, or turning credits off.
    /// </summary>
    public async Task<int> SaveAsync(
        int id,
        CurrencyRequest request,
        string actor,
        CancellationToken ct
    ) =>
        (await SaveManyAsync([new(id, request)], actor, dryRun: false, ct).ConfigureAwait(false))[0]
            .Require();

    /// <summary>
    /// Adds or changes several currencies at once, each checked as <see cref="SaveAsync"/> checks
    /// one: a refused one is left out with why and the rest are saved together. On a dry run
    /// nothing is saved.
    /// </summary>
    public async Task<ImmutableArray<BatchSaved>> SaveManyAsync(
        IReadOnlyList<BatchSave<CurrencyRequest>> items,
        string actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        // Every currency: a name and a kind are each one currency's, whichever row asks.
        var all = await dbCtx.CurrencyTypes.ToListAsync(ct).ConfigureAwait(false);
        var inUse = await InUseAsync(
                dbCtx,
                [.. items.Where(x => x.Id != 0).Select(x => x.Id).Distinct()],
                ct
            )
            .ConfigureAwait(false);

        var saved = await BatchSaves
            .SaveAsync(
                dbCtx,
                items,
                item =>
                {
                    var request = item.Request;
                    var name = (request.Name ?? string.Empty).Trim().ToLowerInvariant();

                    if (!NamePattern().IsMatch(name))
                        throw new ArgumentException(
                            $"A currency's name is how :give names it: lowercase letters, digits and _, {NAME_MAX_LENGTH} at most."
                        );

                    if (CurrencyKeys.TypeOf(request.Type) is not { } type)
                        throw new ArgumentException(
                            "A currency is credits, silver, emeralds or activity points."
                        );

                    int? activityPointType =
                        type == CurrencyType.ActivityPoints ? request.ActivityPointType : null;

                    if (
                        type == CurrencyType.ActivityPoints
                        && activityPointType is not (>= 0 and <= ACTIVITY_POINT_TYPE_MAX)
                    )
                        throw new ArgumentException(
                            $"Activity points need the number the client shows them by, 0 to {ACTIVITY_POINT_TYPE_MAX} (0 is duckets, 5 diamonds)."
                        );

                    var row =
                        item.Id == 0
                            ? null
                            : all.FirstOrDefault(x => x.Id == item.Id)
                                ?? throw new ArgumentException($"There is no currency {item.Id}.");
                    var others = all.Where(x => !ReferenceEquals(x, row)).ToList();

                    if (
                        others.Any(x =>
                            string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)
                        )
                    )
                        throw new ArgumentException($"There is a currency called {name} already.");

                    if (
                        others.Any(x =>
                            x.CurrencyType == type && x.ActivityPointType == activityPointType
                        )
                    )
                        throw new ArgumentException(
                            activityPointType is { } number
                                ? $"Activity points {number} are a currency already."
                                : $"{CurrencyKeys.NameOf(type)} is a currency already."
                        );

                    if (
                        row is not null
                        && (row.CurrencyType != type || row.ActivityPointType != activityPointType)
                        && inUse.TryGetValue(row.Id, out var use)
                    )
                        throw new ArgumentException(
                            $"{use}, kept in what it is now; it can't become another kind. Add a new currency instead."
                        );

                    var enabled = request.Enabled ?? row?.Enabled ?? true;

                    if (type == CurrencyType.Credits && !enabled)
                        throw new ArgumentException(
                            "Credits can't be turned off; every wallet has them."
                        );

                    if (row is null)
                    {
                        row = new CurrencyTypeEntity
                        {
                            Name = name,
                            CurrencyType = type,
                            Enabled = enabled,
                        };
                        dbCtx.CurrencyTypes.Add(row);
                        all.Add(row);
                    }

                    row.Name = name;
                    row.CurrencyType = type;
                    row.ActivityPointType = activityPointType;
                    row.Enabled = enabled;

                    return row;
                },
                x => x.Id,
                dryRun,
                ct
            )
            .ConfigureAwait(false);

        if (dryRun || !saved.Any(x => x.Done))
            return saved;

        await currencies.ReloadAsync(ct).ConfigureAwait(false);

        foreach (var row in all.Where(x => saved.Any(done => done.Done && done.Id == x.Id)))
            logger.LogInformation(
                "{Actor} saved the currency {CurrencyId} ({Name}: {Type} {ActivityPointType}, enabled {Enabled})",
                actor,
                row.Id,
                row.Name,
                row.CurrencyType,
                row.ActivityPointType,
                row.Enabled
            );

        return saved;
    }

    /// <summary>
    /// Deletes a currency nothing uses; false when there is none. Refused, with why, while
    /// players hold it, offers are priced in it or vouchers give it: turn it off instead.
    /// </summary>
    public async Task<bool> DeleteAsync(int id, string actor, CancellationToken ct)
    {
        var removed = (await DeleteManyAsync([id], actor, dryRun: false, ct).ConfigureAwait(false))[
            0
        ];

        removed.Require();

        return !removed.Gone;
    }

    /// <summary>
    /// Deletes several currencies at once, each as <see cref="DeleteAsync"/> deletes one: credits
    /// and a currency in use stay, with why. On a dry run none is deleted.
    /// </summary>
    public async Task<ImmutableArray<BatchSaved>> DeleteManyAsync(
        IReadOnlyList<int> ids,
        string actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await dbCtx
            .CurrencyTypes.Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct)
            .ConfigureAwait(false);
        var inUse = await InUseAsync(dbCtx, [.. rows.Keys], ct).ConfigureAwait(false);

        var removed = await BatchSaves
            .RemoveAsync(
                dbCtx,
                ids,
                rows,
                row =>
                    row.CurrencyType == CurrencyType.Credits
                        ? "Credits can't be deleted; every wallet has them."
                    : inUse.TryGetValue(row.Id, out var use) ? $"{use}; turn it off instead."
                    : null,
                dryRun,
                ct
            )
            .ConfigureAwait(false);

        if (dryRun || !removed.Any(x => x.Done))
            return removed;

        await currencies.ReloadAsync(ct).ConfigureAwait(false);

        foreach (var gone in removed.Where(x => x.Done))
            logger.LogInformation(
                "{Actor} deleted the currency {CurrencyId} ({Name})",
                actor,
                gone.Id,
                rows[gone.Id].Name
            );

        return removed;
    }

    /// <summary>What keeps each of these currencies in use, in words; one nothing uses is left out.</summary>
    private async Task<Dictionary<int, string>> InUseAsync(
        TurboDbContext dbCtx,
        IReadOnlyCollection<int> ids,
        CancellationToken ct
    )
    {
        var use = new Dictionary<int, string>();

        if (ids.Count == 0)
            return use;

        var holders = await dbCtx
            .PlayerCurrencies.Where(x => ids.Contains(x.CurrencyTypeEntityId))
            .GroupBy(x => x.CurrencyTypeEntityId)
            .Select(x => new { x.Key, Count = x.Count() })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var offers = await dbCtx
            .CatalogOffers.Where(x =>
                x.CurrencyTypeId != null && ids.Contains(x.CurrencyTypeId.Value)
            )
            .GroupBy(x => x.CurrencyTypeId!.Value)
            .Select(x => new { x.Key, Count = x.Count() })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var vouchers = await dbCtx
            .Vouchers.Where(x =>
                x.CurrencyTypeEntityId != null && ids.Contains(x.CurrencyTypeEntityId.Value)
            )
            .GroupBy(x => x.CurrencyTypeEntityId!.Value)
            .Select(x => new { x.Key, Count = x.Count() })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // The first that applies names it, as one currency's check always did: players, offers, vouchers.
        foreach (var x in holders)
            use.TryAdd(x.Key, $"{x.Count} {(x.Count == 1 ? "player holds" : "players hold")} it");

        foreach (var x in offers)
            use.TryAdd(
                x.Key,
                $"{x.Count} catalog {(x.Count == 1 ? "offer is" : "offers are")} priced in it"
            );

        foreach (var x in vouchers)
            use.TryAdd(x.Key, $"{x.Count} {(x.Count == 1 ? "voucher gives" : "vouchers give")} it");

        // An achievement's level pays in a kind of currency, whichever row the hotel has for
        // it, and one no player sees still owes the awards it opened. The catalog publishes
        // nothing while a definition names a kind the hotel lacks.
        var paid = achievements
            .Current.Select(definition =>
                definition
                    .Levels.SelectMany(x => x.Rewards)
                    .Where(x => x.Handler == AchievementReward.WALLET)
                    .Select(x => x.Currency)
                    .OfType<CurrencyKind>()
                    .ToHashSet()
            )
            .Where(x => x.Count > 0)
            .ToList();

        if (paid.Count == 0)
            return use;

        var kinds = await dbCtx
            .CurrencyTypes.AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new
            {
                x.Id,
                x.CurrencyType,
                x.ActivityPointType,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        foreach (var x in kinds)
        {
            var kind = new CurrencyKind
            {
                CurrencyType = x.CurrencyType,
                ActivityPointType = x.ActivityPointType,
            };

            if (paid.Count(pays => pays.Contains(kind)) is > 0 and var count)
                use.TryAdd(
                    x.Id,
                    $"{count} {(count == 1 ? "achievement pays" : "achievements pay")} in it"
                );
        }

        return use;
    }

    [GeneratedRegex("^[a-z0-9_]{1,32}$")]
    private static partial Regex NamePattern();
}
