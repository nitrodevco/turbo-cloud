using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Database.Entities;
using Turbo.Database.Entities.Gamedata;
using Turbo.Habbo.Files;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Gamedata.Figures;

/// <summary>
/// The hotel's figure data read from its rows (<c>figure_colors</c>, <c>figure_set_types</c>,
/// <c>figure_sets</c> with their parts) as records in their one shape (<see cref="FigureRecords"/>):
/// what the client's file, the figure rules, the panel and the history all read. A record's
/// numbers are the hotel's - a colour's and a piece's id is its row's, a part's its
/// <see cref="FigurePartEntity.Number"/>.
/// </summary>
internal static class FigureRows
{
    private const char HIDDEN_LAYER_SEPARATOR = ',';

    /// <summary>The tables <see cref="ReadAllAsync"/> reads.</summary>
    public static readonly Type[] TABLES =
    [
        typeof(FigureColorEntity),
        typeof(FigureSetTypeEntity),
        typeof(FigureSetEntity),
        typeof(FigureSetPartEntity),
        typeof(FigurePartEntity),
    ];

    /// <summary>Every record, for the file the client loads and the rules a figure is checked by.</summary>
    public static async Task<List<(FigureRecordKind Kind, JsonObject Record)>> ReadAllAsync(
        TurboDbContext dbCtx,
        CancellationToken ct
    )
    {
        var records = new List<(FigureRecordKind, JsonObject)>();

        foreach (var kind in Enum.GetValues<FigureRecordKind>())
        foreach (var row in await ReadAsync(dbCtx, kind, null, false, ct).ConfigureAwait(false))
            records.Add((kind, row.Record));

        return records;
    }

    /// <summary>
    /// What the rows <see cref="ReadAllAsync"/> reads stand at, read before them. Every figure
    /// edit, import and rollback is a change set; the rows are counted for one added or removed
    /// without.
    /// </summary>
    public static async Task<FigureStamp> StampAsync(TurboDbContext dbCtx, CancellationToken ct) =>
        new(
            await RowsStamp.ReadAsync(dbCtx, dbCtx.FigureColors, ct).ConfigureAwait(false),
            await RowsStamp.ReadAsync(dbCtx, dbCtx.FigureSetTypes, ct).ConfigureAwait(false),
            await RowsStamp.ReadAsync(dbCtx, dbCtx.FigureSets, ct).ConfigureAwait(false),
            await RowsStamp.ReadAsync(dbCtx, dbCtx.FigureSetParts, ct).ConfigureAwait(false)
        );

    /// <summary>
    /// The records of a kind, those under the group when one is named: a palette's colours, a
    /// kind of clothing's pieces, a kind by its own type.
    /// </summary>
    public static async Task<List<FigureRow>> ReadAsync(
        TurboDbContext dbCtx,
        FigureRecordKind kind,
        string? group,
        bool tracked,
        CancellationToken ct
    )
    {
        switch (kind)
        {
            case FigureRecordKind.Color:
            {
                var colors = Tracking(dbCtx.FigureColors, tracked);

                if (group is not null)
                {
                    if (!TryNumber(group, out var palette))
                        return [];

                    colors = colors.Where(x => x.FigurePaletteEntityId == palette);
                }

                return
                [
                    .. (await colors.ToListAsync(ct).ConfigureAwait(false)).Select(
                        x => new FigureRow(kind, x, Record(x))
                    ),
                ];
            }
            case FigureRecordKind.SetType:
            {
                var types = Tracking(dbCtx.FigureSetTypes, tracked);

                if (group is not null)
                    types = types.Where(x => x.Type == group);

                return
                [
                    .. (await types.ToListAsync(ct).ConfigureAwait(false)).Select(
                        x => new FigureRow(kind, x, Record(x))
                    ),
                ];
            }
            default:
            {
                var sets = Tracking(dbCtx.FigureSets, tracked);

                if (group is not null)
                    sets = sets.Where(x => x.Type == group);

                return
                [
                    .. (await WithParts(sets).ToListAsync(ct).ConfigureAwait(false)).Select(
                        x => new FigureRow(kind, x, Record(x))
                    ),
                ];
            }
        }
    }

    /// <summary>The records of a kind with these keys, by key, to change: a key no record has is not in it.</summary>
    public static async Task<Dictionary<string, FigureRow>> FindAsync(
        TurboDbContext dbCtx,
        FigureRecordKind kind,
        IReadOnlyCollection<string> keys,
        CancellationToken ct
    )
    {
        List<FigureRow> rows;

        switch (kind)
        {
            case FigureRecordKind.Color:
            {
                var ids = keys.Select(ColorIdOf).OfType<int>().ToList();

                rows =
                [
                    .. (
                        await dbCtx
                            .FigureColors.Where(x => ids.Contains(x.Id))
                            .ToListAsync(ct)
                            .ConfigureAwait(false)
                    ).Select(x => new FigureRow(kind, x, Record(x))),
                ];

                break;
            }
            case FigureRecordKind.SetType:
                rows =
                [
                    .. (
                        await dbCtx
                            .FigureSetTypes.Where(x => keys.Contains(x.Type))
                            .ToListAsync(ct)
                            .ConfigureAwait(false)
                    ).Select(x => new FigureRow(kind, x, Record(x))),
                ];

                break;
            default:
            {
                var ids = keys.Where(x => TryNumber(x, out _)).Select(Number).ToList();

                rows =
                [
                    .. (
                        await WithParts(dbCtx.FigureSets.Where(x => ids.Contains(x.Id)))
                            .ToListAsync(ct)
                            .ConfigureAwait(false)
                    ).Select(x => new FigureRow(kind, x, Record(x))),
                ];

                break;
            }
        }

        // A colour is asked for by its palette too: one of that id in another palette is not it.
        return rows.Where(x => keys.Contains(x.Key))
            .ToDictionary(x => x.Key, StringComparer.Ordinal);
    }

    /// <summary>The id a colour's key (<c>palette/id</c>) names; null for a key that is not one.</summary>
    public static int? ColorIdOf(string key)
    {
        var slash = key.IndexOf('/', StringComparison.Ordinal);

        return
            slash > 0 && TryNumber(key[..slash], out _) && TryNumber(key[(slash + 1)..], out var id)
            ? id
            : null;
    }

    public static bool TryNumber(string text, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);

    public static JsonObject Record(FigureColorEntity color) =>
        new()
        {
            [FigureRecords.PALETTE] = color.FigurePaletteEntityId,
            [FigureRecords.ID] = color.Id,
            [FigureRecords.INDEX] = color.Index,
            [FigureRecords.CLUB] = color.Club,
            [FigureRecords.SELECTABLE] = color.Selectable,
            [FigureRecords.HEX] = color.Hex,
        };

    public static JsonObject Record(FigureSetTypeEntity type) =>
        new()
        {
            [FigureRecords.TYPE] = type.Type,
            [FigureRecords.PALETTE_ID] = type.FigurePaletteEntityId,
            [FigureRecords.MAND_M_0] = type.MandatoryMale,
            [FigureRecords.MAND_F_0] = type.MandatoryFemale,
            [FigureRecords.MAND_M_1] = type.MandatoryMaleClub,
            [FigureRecords.MAND_F_1] = type.MandatoryFemaleClub,
        };

    /// <summary>A piece's record; its parts must be loaded, each with its part (<see cref="WithParts"/>).</summary>
    public static JsonObject Record(FigureSetEntity set)
    {
        var parts = new JsonArray();

        foreach (var link in (set.Parts ?? []).OrderBy(x => x.Position).ThenBy(x => x.Id))
        {
            var part = new JsonObject
            {
                [FigureRecords.ID] = link.Part!.Number,
                [FigureRecords.TYPE] = link.Part.Type,
                [FigureRecords.COLORABLE] = link.Colorable,
                [FigureRecords.INDEX] = link.Index,
                [FigureRecords.COLOR_INDEX] = link.ColorIndex,
            };

            if (link.PaletteMapId is { } map)
                part[FigureRecords.PALETTE_MAP_ID] = map;

            if (link.Breed is { } breed)
                part[FigureRecords.BREED] = breed;

            parts.Add(part);
        }

        return new JsonObject
        {
            [FigureRecords.ID] = set.Id,
            [FigureRecords.TYPE] = set.Type,
            [FigureRecords.GENDER] = set.Gender,
            [FigureRecords.CLUB] = set.Club,
            [FigureRecords.COLORABLE] = set.Colorable,
            [FigureRecords.SELECTABLE] = set.Selectable,
            [FigureRecords.PRESELECTABLE] = set.Preselectable,
            [FigureRecords.SELLABLE] = set.Sellable,
            [FigureRecords.PARTS] = parts,
            [FigureRecords.HIDDEN_LAYERS] = new JsonArray([
                .. HiddenLayers(set.HiddenLayers).Select(x => (JsonNode)x),
            ]),
        };
    }

    public static string[] HiddenLayers(string stored) =>
        stored.Split(HIDDEN_LAYER_SEPARATOR, StringSplitOptions.RemoveEmptyEntries);

    public static string HiddenLayers(IEnumerable<string> layers) =>
        string.Join(HIDDEN_LAYER_SEPARATOR, layers);

    public static IQueryable<FigureSetEntity> WithParts(IQueryable<FigureSetEntity> sets) =>
        sets.Include(x => x.Parts!).ThenInclude(x => x.Part);

    private static IQueryable<T> Tracking<T>(DbSet<T> rows, bool tracked)
        where T : TurboEntity => tracked ? rows : rows.AsNoTracking();

    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);
}
