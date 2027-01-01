using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Database.Context;
using Turbo.Database.Entities.Navigator;
using Turbo.Primitives.Navigator;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Content;

/// <summary>
/// The navigator's categories as staff edit them: the room categories (<c>navigator_flatcats</c>),
/// the event categories (<c>navigator_eventcats</c>) and the tabs along the navigator's top
/// (<c>navigator_top_level_contexts</c>). Each change reloads the navigator's cache
/// (<see cref="INavigatorProvider.ReloadAsync"/>), and a renamed or removed category drops the
/// listings kept under it, so players see it the next time they open the navigator.
/// </summary>
public sealed class AdminNavigatorEditor(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    INavigatorProvider navigator,
    IGrainFactory grainFactory,
    ILogger<AdminNavigatorEditor> logger
)
{
    public const int NAME_MAX_LENGTH = 100;

    public async Task<NavigatorContentResponse> GetAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rooms = await dbCtx
            .Rooms.AsNoTracking()
            .Where(x => x.NavigatorCategoryEntityId != null)
            .GroupBy(x => x.NavigatorCategoryEntityId!.Value)
            .Select(x => new { Id = x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, ct)
            .ConfigureAwait(false);
        var events = await dbCtx
            .RoomEvents.AsNoTracking()
            .GroupBy(x => x.NavigatorEventCategoryEntityId)
            .Select(x => new { Id = x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, ct)
            .ConfigureAwait(false);
        var flats = await dbCtx
            .NavigatorFlatCategories.AsNoTracking()
            .OrderBy(x => x.OrderNum)
            .ThenBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var eventCategories = await dbCtx
            .NavigatorEventCategories.AsNoTracking()
            .OrderBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var contexts = await dbCtx
            .NavigatorTopLevelContexts.AsNoTracking()
            .OrderBy(x => x.OrderNum)
            .ThenBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return new NavigatorContentResponse(
            [
                .. flats.Select(x => new NavigatorFlatCategoryItem(
                    x.Id,
                    x.Name,
                    x.Visible,
                    x.StaffOnly,
                    x.MinRank,
                    x.RequiredNode,
                    x.OrderNum,
                    x.Automatic,
                    x.AutomaticCategory,
                    x.GlobalCategory,
                    rooms.GetValueOrDefault(x.Id)
                )),
            ],
            [
                .. eventCategories.Select(x => new NavigatorEventCategoryItem(
                    x.Id,
                    x.Name,
                    x.Visible,
                    events.GetValueOrDefault(x.Id)
                )),
            ],
            [
                .. contexts.Select(x => new NavigatorContextItem(
                    x.Id,
                    x.SearchCode,
                    x.Visible,
                    x.OrderNum
                )),
            ]
        );
    }

    /// <summary>Adds a room category (id 0) or changes one.</summary>
    public async Task<int> SaveFlatCategoryAsync(
        int id,
        NavigatorFlatCategoryRequest request,
        CancellationToken ct
    ) =>
        (
            await SaveFlatCategoriesAsync([new(id, request)], dryRun: false, ct)
                .ConfigureAwait(false)
        )[0]
            .Require();

    /// <summary>
    /// Adds or changes several room categories at once, each checked as one is: a refused one is
    /// left out with why and the rest are saved together. On a dry run nothing is saved.
    /// </summary>
    public async Task<ImmutableArray<BatchSaved>> SaveFlatCategoriesAsync(
        IReadOnlyList<BatchSave<NavigatorFlatCategoryRequest>> items,
        bool dryRun,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var (rows, holders) = await LoadAsync(
                dbCtx.NavigatorFlatCategories,
                items,
                x => x.Name,
                x => x.Id,
                x => x.Name,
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
                    var name = Name(request.Name);
                    var node = Optional(request.RequiredNode);

                    if (node is not null && !PermissionNodeFormat.IsValidNode(node))
                        throw new ArgumentException($"{node} is not a permission node.");

                    if (request.MinRank is < 1)
                        throw new ArgumentException("The lowest rank is 1, a player's.");

                    var row = Row(rows, item.Id, "category");

                    // Asked only of a new name: Habbo's own categories hold two pairs of one name
                    // (Trading and a hidden TRADING), and each can still be changed otherwise.
                    if (
                        row?.Name != name
                        && holders.TryGetValue(name, out var named)
                        && !ReferenceEquals(named, row)
                    )
                        throw new ArgumentException(
                            $"There is a category {name}: its name is its search code, so it must be its own."
                        );

                    if (row is null)
                    {
                        row = new NavigatorFlatCategoryEntity
                        {
                            Name = name,
                            Visible = true,
                            Automatic = false,
                            StaffOnly = false,
                            MinRank = 1,
                            OrderNum = 0,
                        };
                        dbCtx.NavigatorFlatCategories.Add(row);
                    }

                    holders.Remove(row.Name);
                    holders[name] = row;

                    row.Name = name;
                    row.Visible = request.Visible ?? row.Visible;
                    row.StaffOnly = request.StaffOnly ?? row.StaffOnly;
                    row.MinRank = request.MinRank ?? row.MinRank;
                    row.RequiredNode = node;
                    row.OrderNum = request.OrderNum ?? row.OrderNum;
                    row.Automatic = request.Automatic ?? row.Automatic;
                    row.AutomaticCategory = Optional(request.AutomaticCategory);
                    row.GlobalCategory = Optional(request.GlobalCategory);

                    return row;
                },
                x => x.Id,
                dryRun,
                ct
            )
            .ConfigureAwait(false);

        if (!dryRun && saved.Any(x => x.Done))
        {
            await ChangedAsync(
                    [.. saved.Where(x => x.Done).Select(x => NavigatorListingKeys.Category(x.Id))],
                    ct
                )
                .ConfigureAwait(false);

            logger.LogInformation(
                "Navigator categories {Ids} saved",
                saved.Where(x => x.Done).Select(x => x.Id)
            );
        }

        return saved;
    }

    /// <summary>Removes a room category no room is in; refused while rooms are.</summary>
    public async Task<bool> DeleteFlatCategoryAsync(int id, CancellationToken ct) =>
        Removed(
            (await DeleteFlatCategoriesAsync([id], dryRun: false, ct).ConfigureAwait(false))[0]
        );

    /// <summary>
    /// Removes several room categories at once; one rooms are in stays, with why. On a dry run
    /// none is removed.
    /// </summary>
    public async Task<ImmutableArray<BatchSaved>> DeleteFlatCategoriesAsync(
        IReadOnlyList<int> ids,
        bool dryRun,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await dbCtx
            .NavigatorFlatCategories.Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct)
            .ConfigureAwait(false);
        var rooms = await dbCtx
            .Rooms.AsNoTracking()
            .Where(x =>
                x.NavigatorCategoryEntityId != null
                && ids.Contains(x.NavigatorCategoryEntityId.Value)
            )
            .GroupBy(x => x.NavigatorCategoryEntityId!.Value)
            .Select(x => new { Id = x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, ct)
            .ConfigureAwait(false);

        var removed = await BatchSaves
            .RemoveAsync(
                dbCtx,
                ids,
                rows,
                row =>
                    rooms.GetValueOrDefault(row.Id) is > 0 and var count
                        ? $"{count} rooms are in {row.Name}: move them to another category first."
                        : null,
                dryRun,
                ct
            )
            .ConfigureAwait(false);

        if (!dryRun && removed.Any(x => x.Done))
        {
            await ChangedAsync(
                    [
                        .. removed
                            .Where(x => x.Done)
                            .Select(x => NavigatorListingKeys.Category(x.Id)),
                    ],
                    ct
                )
                .ConfigureAwait(false);

            logger.LogInformation(
                "Navigator categories {Ids} removed",
                removed.Where(x => x.Done).Select(x => x.Id)
            );
        }

        return removed;
    }

    /// <summary>Adds an event category (id 0) or changes one.</summary>
    public async Task<int> SaveEventCategoryAsync(
        int id,
        NavigatorEventCategoryRequest request,
        CancellationToken ct
    ) =>
        (
            await SaveEventCategoriesAsync([new(id, request)], dryRun: false, ct)
                .ConfigureAwait(false)
        )[0]
            .Require();

    /// <summary>
    /// Adds or changes several event categories at once, each checked as one is: a refused one
    /// is left out with why and the rest are saved together. On a dry run nothing is saved.
    /// </summary>
    public async Task<ImmutableArray<BatchSaved>> SaveEventCategoriesAsync(
        IReadOnlyList<BatchSave<NavigatorEventCategoryRequest>> items,
        bool dryRun,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        // A handful of rows, and a new one's number is checked against every one of them.
        var rows = await dbCtx
            .NavigatorEventCategories.ToDictionaryAsync(x => x.Id, ct)
            .ConfigureAwait(false);

        var saved = await BatchSaves
            .SaveAsync(
                dbCtx,
                items,
                item =>
                {
                    var name = Name(item.Request.Name);
                    var row = Row(rows, item.Id, "event category");

                    // The client titles an event category by its number, never its name
                    // (RoomAdsCatalogWidget: navigator.searchcode.title.eventcategory__<id>), so
                    // the number is what one is, and it keeps it.
                    if (item.Request.Number is { } number && number != row?.Id)
                    {
                        if (row is not null)
                            throw new ArgumentException(
                                $"Event category {row.Id} keeps its number: the client titles it by it."
                            );

                        if (number < 1)
                            throw new ArgumentException("An event category's number is 1 or more.");

                        if (rows.ContainsKey(number))
                            throw new ArgumentException(
                                $"There is an event category {number} already."
                            );
                    }

                    if (row is null)
                    {
                        row = new NavigatorEventCategoryEntity { Name = name, Visible = true };

                        // Left out, the database gives it the next free number.
                        if (item.Request.Number is { } asked)
                        {
                            row.Id = asked;
                            rows[asked] = row;
                        }

                        dbCtx.NavigatorEventCategories.Add(row);
                    }

                    row.Name = name;
                    row.Visible = item.Request.Visible ?? row.Visible;

                    return row;
                },
                x => x.Id,
                dryRun,
                ct
            )
            .ConfigureAwait(false);

        if (!dryRun && saved.Any(x => x.Done))
            await ChangedAsync([NavigatorListingKeys.EVENTS], ct).ConfigureAwait(false);

        return saved;
    }

    /// <summary>Removes an event category no event is in; refused while events are.</summary>
    public async Task<bool> DeleteEventCategoryAsync(int id, CancellationToken ct) =>
        Removed(
            (await DeleteEventCategoriesAsync([id], dryRun: false, ct).ConfigureAwait(false))[0]
        );

    /// <summary>
    /// Removes several event categories at once; one events are in stays, with why. On a dry run
    /// none is removed.
    /// </summary>
    public async Task<ImmutableArray<BatchSaved>> DeleteEventCategoriesAsync(
        IReadOnlyList<int> ids,
        bool dryRun,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await dbCtx
            .NavigatorEventCategories.Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct)
            .ConfigureAwait(false);
        var used = (
            await dbCtx
                .RoomEvents.AsNoTracking()
                .Where(x => ids.Contains(x.NavigatorEventCategoryEntityId))
                .Select(x => x.NavigatorEventCategoryEntityId)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToHashSet();

        var removed = await BatchSaves
            .RemoveAsync(
                dbCtx,
                ids,
                rows,
                row =>
                    used.Contains(row.Id)
                        ? $"Events are in {row.Name}: hide it instead, or remove it when they are over."
                        : null,
                dryRun,
                ct
            )
            .ConfigureAwait(false);

        if (!dryRun && removed.Any(x => x.Done))
            await ChangedAsync([NavigatorListingKeys.EVENTS], ct).ConfigureAwait(false);

        return removed;
    }

    /// <summary>Adds a navigator tab by its search code (id 0), or changes one.</summary>
    public async Task<int> SaveContextAsync(
        int id,
        NavigatorContextRequest request,
        CancellationToken ct
    ) =>
        (await SaveContextsAsync([new(id, request)], dryRun: false, ct).ConfigureAwait(false))[0]
            .Require();

    /// <summary>
    /// Adds or changes several navigator tabs at once, each checked as one is: a refused one is
    /// left out with why and the rest are saved together. On a dry run nothing is saved.
    /// </summary>
    public async Task<ImmutableArray<BatchSaved>> SaveContextsAsync(
        IReadOnlyList<BatchSave<NavigatorContextRequest>> items,
        bool dryRun,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var (rows, holders) = await LoadAsync(
                dbCtx.NavigatorTopLevelContexts,
                items,
                x => x.SearchCode,
                x => x.Id,
                x => x.SearchCode,
                ct
            )
            .ConfigureAwait(false);

        var saved = await BatchSaves
            .SaveAsync(
                dbCtx,
                items,
                item =>
                {
                    var code = (item.Request.SearchCode ?? string.Empty).Trim();

                    if (code.Length is 0 or > NAME_MAX_LENGTH || code.Any(char.IsWhiteSpace))
                        throw new ArgumentException("A tab is a search code, such as hotel_view.");

                    var row = Row(rows, item.Id, "tab");

                    if (holders.TryGetValue(code, out var named) && !ReferenceEquals(named, row))
                        throw new ArgumentException($"There is a tab {code} already.");

                    if (row is null)
                    {
                        row = new NavigatorTopLevelContextEntity
                        {
                            SearchCode = code,
                            Visible = true,
                            OrderNum = 0,
                        };
                        dbCtx.NavigatorTopLevelContexts.Add(row);
                    }

                    holders.Remove(row.SearchCode);
                    holders[code] = row;

                    row.SearchCode = code;
                    row.Visible = item.Request.Visible ?? row.Visible;
                    row.OrderNum = item.Request.OrderNum ?? row.OrderNum;

                    return row;
                },
                x => x.Id,
                dryRun,
                ct
            )
            .ConfigureAwait(false);

        if (!dryRun && saved.Any(x => x.Done))
            await ChangedAsync([], ct).ConfigureAwait(false);

        return saved;
    }

    public async Task<bool> DeleteContextAsync(int id, CancellationToken ct) =>
        Removed((await DeleteContextsAsync([id], dryRun: false, ct).ConfigureAwait(false))[0]);

    /// <summary>Removes several navigator tabs at once; on a dry run none is removed.</summary>
    public async Task<ImmutableArray<BatchSaved>> DeleteContextsAsync(
        IReadOnlyList<int> ids,
        bool dryRun,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await dbCtx
            .NavigatorTopLevelContexts.Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct)
            .ConfigureAwait(false);
        var removed = await BatchSaves
            .RemoveAsync(dbCtx, ids, rows, _ => null, dryRun, ct)
            .ConfigureAwait(false);

        if (!dryRun && removed.Any(x => x.Done))
            await ChangedAsync([], ct).ConfigureAwait(false);

        return removed;
    }

    /// <summary>
    /// What a batch stands on: the rows it changes, by id, and who has each name it asks for
    /// (case ignored, as the database compares them), which the batch keeps up as it takes and
    /// frees names.
    /// </summary>
    private static async Task<(
        Dictionary<int, TRow> Rows,
        Dictionary<string, TRow> Holders
    )> LoadAsync<TRow, TRequest>(
        DbSet<TRow> table,
        IReadOnlyList<BatchSave<TRequest>> items,
        Func<TRequest, string?> asked,
        Func<TRow, int> idOf,
        Func<TRow, string> nameOf,
        CancellationToken ct
    )
        where TRow : class
    {
        var ids = items.Where(x => x.Id != 0).Select(x => x.Id).ToHashSet();
        var names = items
            .Select(x => (asked(x.Request) ?? string.Empty).Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // These tables are a handful of rows each, and a name is compared as the batch needs it
        // here rather than in a query whose comparison is the database's to choose.
        var all = await table.ToListAsync(ct).ConfigureAwait(false);
        var holders = new Dictionary<string, TRow>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in all.Where(x => names.Contains(nameOf(x))))
            holders.TryAdd(nameOf(row), row);

        return (all.Where(x => ids.Contains(idOf(x))).ToDictionary(idOf), holders);
    }

    /// <summary>The row an item changes; null for one to add. One that is gone is refused.</summary>
    private static TRow? Row<TRow>(Dictionary<int, TRow> rows, int id, string what)
        where TRow : class =>
        id == 0 ? null
        : rows.TryGetValue(id, out var row) ? row
        : throw new ArgumentException($"There is no {what} {id}.");

    /// <summary>Whether a row was removed: false when there was none, and a refusal throws with why.</summary>
    private static bool Removed(BatchSaved removed)
    {
        removed.Require();

        return !removed.Gone;
    }

    /// <summary>The navigator reads its categories again, and drops the listings kept under these keys.</summary>
    private async Task ChangedAsync(IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        await navigator.ReloadAsync(ct).ConfigureAwait(false);

        if (keys.Count > 0)
            await grainFactory
                .GetRoomDirectoryGrain()
                .PublishListingChangesAsync(keys, ct)
                .ConfigureAwait(false);
    }

    private static string Name(string? name)
    {
        name = (name ?? string.Empty).Trim();

        if (name.Length is 0 or > NAME_MAX_LENGTH)
            throw new ArgumentException(
                $"A category needs a name, {NAME_MAX_LENGTH} characters at most."
            );

        return name;
    }

    private static string? Optional(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
