using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Turbo.Admin.Api;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Configuration;
using Turbo.Admin.Content;
using Turbo.Database.Context;
using Turbo.Database.Entities.Room;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Providers;
using Turbo.Primitives.Rooms.Snapshots.Mapping;

namespace Turbo.Admin.Rooms;

/// <summary>
/// The room models (<c>room_models</c>) as staff edit them: the floor plans a room can be built
/// on. A model is checked the way a room reads it before it is saved, so one that would be left
/// out at startup is refused with why, and each change is put in the model cache
/// (<see cref="IRoomModelProvider"/>) at once. A room keeps the plan it loaded with, so the rooms
/// built on a changed model take it the next time they load. A room's own floor plan
/// (<see cref="RoomModelNames"/>) is the room's: it is listed, and removed once no room is on it,
/// but changed only in the room, whose floor plan editor moves what stands on it.
/// </summary>
public sealed class AdminRoomModelEditor(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IRoomModelProvider models,
    IOptions<AdminConfig> config
)
{
    public const int NAME_MAX_LENGTH = 100;

    public const string KIND_STOCK = "stock";
    public const string KIND_OWN = "own";
    public const string KIND_ALL = "all";

    private const string ESCAPE = "\\";
    private const char STORED_ROW_END = '\r';
    private const char SHOWN_ROW_END = '\n';

    private static readonly ListSorts<RoomModelEntity> SORTS = new ListSorts<RoomModelEntity>()
        .Add("name", ListOrder.ASC, x => x.Name, x => x.Id)
        .Add("id", ListOrder.ASC, x => x.Id);

    /// <summary>
    /// One page of the models whose name holds <paramref name="text"/>: the hotel's
    /// (<see cref="KIND_STOCK"/>, the default), the rooms' own (<see cref="KIND_OWN"/>) or both.
    /// </summary>
    public async Task<RoomModelListResponse> ListAsync(
        string? text,
        string? kind,
        int page,
        string? sort,
        string? dir,
        CancellationToken ct
    )
    {
        var pageSize = Math.Max(1, config.Value.RoomModelsPageSize);
        var order = SORTS.Resolve(sort, dir);
        var term = (text ?? string.Empty).Trim();

        if (term.Length > NAME_MAX_LENGTH)
            term = term[..NAME_MAX_LENGTH];

        page = Math.Max(1, page);

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = dbCtx.RoomModels.AsNoTracking();

        rows = kind switch
        {
            KIND_ALL => rows,
            KIND_OWN => rows.Where(x => x.Custom),
            _ => rows.Where(x => !x.Custom),
        };

        if (term.Length > 0)
        {
            var like = term.Replace(ESCAPE, ESCAPE + ESCAPE, StringComparison.Ordinal)
                .Replace("%", ESCAPE + "%", StringComparison.Ordinal)
                .Replace("_", ESCAPE + "_", StringComparison.Ordinal);

            rows = rows.Where(x => EF.Functions.Like(x.Name, "%" + like + "%", ESCAPE));
        }

        var total = await rows.CountAsync(ct).ConfigureAwait(false);
        var shown = await SORTS
            .Apply(rows, order)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var ids = shown.ConvertAll(x => x.Id);
        var rooms = await dbCtx
            .Rooms.AsNoTracking()
            .Where(x => ids.Contains(x.RoomModelEntityId))
            .GroupBy(x => x.RoomModelEntityId)
            .Select(x => new { Id = x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, ct)
            .ConfigureAwait(false);

        return new RoomModelListResponse(
            total,
            page,
            pageSize,
            order,
            [.. shown.Select(x => Item(x, rooms.GetValueOrDefault(x.Id)))],
            false
        );
    }

    /// <summary>One model with its heightmap; null when there is none.</summary>
    public async Task<RoomModelDetail?> GetAsync(int id, CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var row = await dbCtx
            .RoomModels.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, ct)
            .ConfigureAwait(false);

        if (row is null)
            return null;

        var rooms = await dbCtx
            .Rooms.AsNoTracking()
            .CountAsync(x => x.RoomModelEntityId == id, ct)
            .ConfigureAwait(false);

        return new RoomModelDetail(Item(row, rooms), string.Join(SHOWN_ROW_END, Rows(row.Model)));
    }

    /// <summary>
    /// Adds a model (<paramref name="id"/> 0) or changes one, and answers its id; null when the
    /// one to change is gone. A refusal throws <see cref="ArgumentException"/> with why.
    /// </summary>
    public async Task<int?> SaveAsync(int id, RoomModelRequest request, CancellationToken ct)
    {
        var saved = (
            await SaveManyAsync([new(id, request)], dryRun: false, ct).ConfigureAwait(false)
        )[0];

        return saved.Gone ? null : saved.Require();
    }

    /// <summary>
    /// Adds or changes several models at once, each checked as <see cref="SaveAsync"/> checks
    /// one: a refused one is left out with why and the rest are saved together. On a dry run
    /// nothing is saved.
    /// </summary>
    public async Task<ImmutableArray<BatchSaved>> SaveManyAsync(
        IReadOnlyList<BatchSave<RoomModelRequest>> items,
        bool dryRun,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var ids = items.Where(x => x.Id != 0).Select(x => x.Id).Distinct().ToList();
        var names = items.Select(x => (x.Request.Name ?? string.Empty).Trim()).Distinct().ToList();
        var rows =
            ids.Count == 0
                ? []
                : await dbCtx
                    .RoomModels.Where(x => ids.Contains(x.Id))
                    .ToDictionaryAsync(x => x.Id, ct)
                    .ConfigureAwait(false);

        // Who has each name the batch asks for, kept up as the batch takes and frees names.
        var holders = new Dictionary<string, RoomModelEntity>(StringComparer.OrdinalIgnoreCase);

        foreach (
            var holder in await dbCtx
                .RoomModels.Where(x => names.Contains(x.Name))
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            holders.TryAdd(holder.Name, holder);

        var saved = await BatchSaves
            .SaveAsync(
                dbCtx,
                items,
                item =>
                {
                    var (name, heightmap, doorX, doorY, doorRotation) = Check(item.Request);
                    RoomModelEntity? row = null;

                    if (item.Id != 0)
                    {
                        if (!rows.TryGetValue(item.Id, out row))
                            return null;

                        if (row.Custom)
                            throw new ArgumentException(
                                "This is a room's own floor plan. Change it in the room, with the floor plan editor."
                            );
                    }

                    if (holders.TryGetValue(name, out var named) && !ReferenceEquals(named, row))
                        throw new ArgumentException($"A model is called {name} already.");

                    if (row is null)
                    {
                        row = new RoomModelEntity
                        {
                            Name = name,
                            Model = heightmap,
                            DoorX = doorX,
                            DoorY = doorY,
                            DoorRotation = doorRotation,
                            Enabled = item.Request.Enabled ?? true,
                            Custom = false,
                        };

                        dbCtx.RoomModels.Add(row);
                    }
                    else
                    {
                        holders.Remove(row.Name);
                        row.Name = name;
                        row.Model = heightmap;
                        row.DoorX = doorX;
                        row.DoorY = doorY;
                        row.DoorRotation = doorRotation;
                        row.Enabled = item.Request.Enabled ?? row.Enabled;
                    }

                    holders[name] = row;

                    return row;
                },
                x => x.Id,
                dryRun,
                ct
            )
            .ConfigureAwait(false);

        if (dryRun)
            return saved;

        var changed = saved.Where(x => x.Done).Select(x => x.Id).ToList();

        if (changed.Count == 1)
            await models.ReloadModelAsync(changed[0], ct).ConfigureAwait(false);
        else if (changed.Count > 1)
            await models.ReloadAsync(ct).ConfigureAwait(false);

        return saved;
    }

    /// <summary>
    /// Removes a model no room is built on; false when there is none. One with rooms on it
    /// throws <see cref="ArgumentException"/>: those rooms would have no floor.
    /// </summary>
    public async Task<bool> DeleteAsync(int id, CancellationToken ct)
    {
        var removed = (await DeleteManyAsync([id], dryRun: false, ct).ConfigureAwait(false))[0];

        removed.Require();

        return !removed.Gone;
    }

    /// <summary>
    /// Removes several models at once, each as <see cref="DeleteAsync"/> removes one: one with
    /// rooms on it stays, with why. On a dry run none is removed.
    /// </summary>
    public async Task<ImmutableArray<BatchSaved>> DeleteManyAsync(
        IReadOnlyList<int> ids,
        bool dryRun,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await dbCtx
            .RoomModels.Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct)
            .ConfigureAwait(false);
        var rooms = await dbCtx
            .Rooms.AsNoTracking()
            .Where(x => ids.Contains(x.RoomModelEntityId))
            .GroupBy(x => x.RoomModelEntityId)
            .Select(x => new { Id = x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, ct)
            .ConfigureAwait(false);

        var removed = await BatchSaves
            .RemoveAsync(
                dbCtx,
                ids,
                rows,
                row =>
                    rooms.GetValueOrDefault(row.Id) switch
                    {
                        0 => null,
                        1 => "A room is built on it, so it can't be removed.",
                        var count => $"{count} rooms are built on it, so it can't be removed.",
                    },
                dryRun,
                ct
            )
            .ConfigureAwait(false);

        if (dryRun)
            return removed;

        foreach (var gone in removed.Where(x => x.Done))
            models.ForgetModel(gone.Id);

        return removed;
    }

    /// <summary>
    /// The hotel's models as a plugin holds them (<c>docs/packs.md</c>), each with its id: those
    /// with one of these names or ids, or all of them when neither is given. The rooms' own are
    /// not part of it.
    /// </summary>
    public async Task<IReadOnlyList<(int Id, RoomModelRequest Model)>> ReadAsync(
        IReadOnlyCollection<string>? names,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = dbCtx.RoomModels.AsNoTracking().Where(x => !x.Custom);

        if (names is not null || ids is not null)
        {
            var named = names ?? [];
            var numbered = ids ?? [];

            rows = rows.Where(x => named.Contains(x.Name) || numbered.Contains(x.Id));
        }

        var found = await rows.OrderBy(x => x.Name)
            .ThenBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return
        [
            .. found.Select(x =>
                (
                    x.Id,
                    new RoomModelRequest(
                        x.Name,
                        string.Join(SHOWN_ROW_END, Rows(x.Model)),
                        x.DoorX,
                        x.DoorY,
                        (int)x.DoorRotation,
                        x.Enabled
                    )
                )
            ),
        ];
    }

    /// <summary>
    /// A model as it would be stored, checked the way a room reads one; a refusal throws
    /// <see cref="ArgumentException"/> with why.
    /// </summary>
    private (string Name, string Heightmap, int DoorX, int DoorY, Rotation DoorRotation) Check(
        RoomModelRequest request
    )
    {
        var name = (request.Name ?? string.Empty).Trim();

        if (name.Length is 0 or > NAME_MAX_LENGTH || name.Any(char.IsWhiteSpace))
            throw new ArgumentException(
                $"A model needs a name without spaces, {NAME_MAX_LENGTH} characters at most."
            );

        if (RoomModelNames.IsOwnedByARoom(name))
            throw new ArgumentException(
                $"{name} is what that room's own floor plan is saved as. Pick another name."
            );

        var heightmap = string.Join(STORED_ROW_END, Rows(request.Model ?? string.Empty));

        if (!models.TryCompile(heightmap, out var compiled, out var reason))
            throw new ArgumentException($"The model does not read: {reason}.");

        var doorX = request.DoorX ?? 0;
        var doorY = request.DoorY ?? 0;
        var doorRotation = (Rotation)(request.DoorRotation ?? (int)Rotation.North);

        if (doorRotation == Rotation.None || !Enum.IsDefined(doorRotation))
            throw new ArgumentException("The door faces one of the eight directions, 0 to 7.");

        if (!IsOpen(compiled, doorX, doorY))
            throw new ArgumentException(
                $"The door is at ({doorX}, {doorY}), which is no open tile of the model."
            );

        return (name, heightmap, doorX, doorY, doorRotation);
    }

    private RoomModelItem Item(RoomModelEntity row, int rooms)
    {
        var reads = models.TryCompile(row.Model, out var compiled, out var reason);

        return new RoomModelItem(
            row.Id,
            row.Name,
            compiled?.Width ?? 0,
            compiled?.Height ?? 0,
            compiled?.Flags.Count(x => x.Has(RoomTileFlags.Open)) ?? 0,
            row.DoorX,
            row.DoorY,
            (int)row.DoorRotation,
            row.Enabled,
            row.Custom,
            rooms,
            reads ? null : reason
        );
    }

    /// <summary>
    /// A heightmap's rows, however its lines end: lower case, nothing trailing a row, and no
    /// empty rows after the last, which is how a text box ends a line rather than a row.
    /// </summary>
    internal static List<string> Rows(string model)
    {
        List<string> rows =
        [
            .. model
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n')
                .ToLowerInvariant()
                .Split('\n')
                .Select(x => x.TrimEnd()),
        ];

        while (rows.Count > 0 && rows[^1].Length == 0)
            rows.RemoveAt(rows.Count - 1);

        return rows;
    }

    private static bool IsOpen(CompiledRoomModelSnapshot compiled, int x, int y) =>
        (uint)x < (uint)compiled.Width
        && (uint)y < (uint)compiled.Height
        && compiled.Flags[(y * compiled.Width) + x].Has(RoomTileFlags.Open);
}
