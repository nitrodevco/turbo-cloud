using System.Collections.Generic;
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
/// Writes figure records to their rows for one unit of work: the one place a record in its one
/// shape (<see cref="FigureRecords"/>) becomes a colour, a kind of clothing or a piece with its
/// parts. An edit, an import and a revert all write through it, so each makes the palette a record
/// names and finds a piece's parts (<see cref="FigurePartBook"/>) the same way. Every row it
/// touches is marked on the context, which an import keeps from looking for changes; whoever owns
/// the context saves it.
/// </summary>
internal sealed class FigureRowWriter
{
    private readonly TurboDbContext _dbCtx;
    private readonly FigurePartBook _parts;
    private readonly HashSet<int> _palettes;

    private FigureRowWriter(TurboDbContext dbCtx, FigurePartBook parts, HashSet<int> palettes)
    {
        _dbCtx = dbCtx;
        _parts = parts;
        _palettes = palettes;
    }

    /// <param name="parts">The part numbers, loaded to be saved with <paramref name="dbCtx"/>.</param>
    public static async Task<FigureRowWriter> CreateAsync(
        TurboDbContext dbCtx,
        FigurePartBook parts,
        CancellationToken ct
    ) =>
        new(
            dbCtx,
            parts,
            [
                .. await dbCtx
                    .FigurePalettes.AsNoTracking()
                    .Select(x => x.Id)
                    .ToListAsync(ct)
                    .ConfigureAwait(false),
            ]
        );

    /// <summary>
    /// Why the tables can't hold a record that <see cref="FigureRecords.Normalize"/> passed; null
    /// when they can.
    /// </summary>
    public static string? Refusal(FigureRecordKind kind, JsonObject record) =>
        kind == FigureRecordKind.Set
        && FigureRows.HiddenLayers(HiddenLayersOf(record)).Length
            > FigureSetEntity.HIDDEN_LAYERS_MAX_LENGTH
            ? "A piece hides too many layers to keep."
            : null;

    /// <summary>The record's new row, added to the context.</summary>
    public TurboEntity Add(FigureRecordKind kind, JsonObject record)
    {
        switch (kind)
        {
            case FigureRecordKind.Color:
            {
                var color = new FigureColorEntity
                {
                    Id = Int(record, FigureRecords.ID),
                    FigurePaletteEntityId = Palette(Int(record, FigureRecords.PALETTE)),
                    Hex = string.Empty,
                };

                Write(color, record);
                _dbCtx.FigureColors.Add(color);

                return color;
            }
            case FigureRecordKind.SetType:
            {
                var type = new FigureSetTypeEntity
                {
                    Type = Str(record, FigureRecords.TYPE),
                    FigurePaletteEntityId = Palette(Int(record, FigureRecords.PALETTE_ID)),
                };

                Write(type, record);
                _dbCtx.FigureSetTypes.Add(type);

                return type;
            }
            default:
            {
                var set = new FigureSetEntity
                {
                    Id = Int(record, FigureRecords.ID),
                    Type = string.Empty,
                    Gender = string.Empty,
                    HiddenLayers = string.Empty,
                };

                Write(set, record);
                _dbCtx.FigureSets.Add(set);
                AddParts(set, record);

                return set;
            }
        }
    }

    /// <summary>The row made the record. A colour's and a piece's number, and a kind's type, stay as they are.</summary>
    public void Update(FigureRow row, JsonObject record)
    {
        switch (row.Entity)
        {
            case FigureColorEntity color:
                color.FigurePaletteEntityId = Palette(Int(record, FigureRecords.PALETTE));
                Write(color, record);

                break;
            case FigureSetTypeEntity type:
                type.FigurePaletteEntityId = Palette(Int(record, FigureRecords.PALETTE_ID));
                Write(type, record);

                break;
            case FigureSetEntity set:
                Write(set, record);

                if (
                    FigureRecords.FieldJson(row.Record, FigureRecords.PARTS)
                    != FigureRecords.FieldJson(record, FigureRecords.PARTS)
                )
                {
                    _dbCtx.FigureSetParts.RemoveRange(set.Parts ?? []);
                    AddParts(set, record);
                }

                break;
        }

        if (_dbCtx.Entry(row.Entity) is { State: EntityState.Unchanged } entry)
            entry.State = EntityState.Modified;
    }

    /// <summary>The row removed; a piece's parts stay, for whoever else names them.</summary>
    public void Remove(FigureRow row)
    {
        if (row.Entity is FigureSetEntity set)
            _dbCtx.FigureSetParts.RemoveRange(set.Parts ?? []);

        _dbCtx.Remove(row.Entity);
    }

    private static void Write(FigureColorEntity color, JsonObject record)
    {
        color.Index = Int(record, FigureRecords.INDEX);
        color.Club = Int(record, FigureRecords.CLUB);
        color.Selectable = Bool(record, FigureRecords.SELECTABLE);
        color.Hex = Str(record, FigureRecords.HEX);
    }

    private static void Write(FigureSetTypeEntity type, JsonObject record)
    {
        type.MandatoryMale = Bool(record, FigureRecords.MAND_M_0);
        type.MandatoryFemale = Bool(record, FigureRecords.MAND_F_0);
        type.MandatoryMaleClub = Bool(record, FigureRecords.MAND_M_1);
        type.MandatoryFemaleClub = Bool(record, FigureRecords.MAND_F_1);
    }

    private static void Write(FigureSetEntity set, JsonObject record)
    {
        set.Type = Str(record, FigureRecords.TYPE);
        set.Gender = Str(record, FigureRecords.GENDER);
        set.Club = Int(record, FigureRecords.CLUB);
        set.Colorable = Bool(record, FigureRecords.COLORABLE);
        set.Selectable = Bool(record, FigureRecords.SELECTABLE);
        set.Preselectable = Bool(record, FigureRecords.PRESELECTABLE);
        set.Sellable = Bool(record, FigureRecords.SELLABLE);
        set.HiddenLayers = FigureRows.HiddenLayers(HiddenLayersOf(record));
    }

    private void AddParts(FigureSetEntity set, JsonObject record)
    {
        var position = 0;

        foreach (var part in (record[FigureRecords.PARTS] as JsonArray ?? []).OfType<JsonObject>())
            _dbCtx.FigureSetParts.Add(
                new FigureSetPartEntity
                {
                    Set = set,
                    Part = _parts.Named(Str(part, FigureRecords.TYPE), Int(part, FigureRecords.ID)),
                    Position = position++,
                    Colorable = Bool(part, FigureRecords.COLORABLE),
                    Index = Int(part, FigureRecords.INDEX),
                    ColorIndex = Int(part, FigureRecords.COLOR_INDEX),
                    PaletteMapId = part[FigureRecords.PALETTE_MAP_ID]?.GetValue<int>(),
                    Breed = part[FigureRecords.BREED]?.GetValue<int>(),
                }
            );
    }

    /// <summary>The palette a record names, made when the hotel has none of that number.</summary>
    private int Palette(int id)
    {
        if (_palettes.Add(id))
            _dbCtx.FigurePalettes.Add(new FigurePaletteEntity { Id = id });

        return id;
    }

    private static IEnumerable<string> HiddenLayersOf(JsonObject record) =>
        (record[FigureRecords.HIDDEN_LAYERS] as JsonArray ?? []).Select(x => x!.GetValue<string>());

    private static int Int(JsonObject record, string field) => record[field]!.GetValue<int>();

    private static bool Bool(JsonObject record, string field) => record[field]!.GetValue<bool>();

    private static string Str(JsonObject record, string field) => record[field]!.GetValue<string>();
}
