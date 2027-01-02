using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Database.Context;
using Turbo.Database.Entities;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Extensions;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Habbo;
using Turbo.Gamedata.Texts;
using Turbo.Habbo.Files;
using Turbo.Primitives.Figures;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players;

namespace Turbo.Gamedata.Figures;

/// <summary>
/// The hotel's figure data (<see cref="IGamedataFigureService"/>): its colours, kinds of clothing
/// and pieces are rows (<see cref="FigureRows"/>), read and written as records in one shape
/// (<see cref="FigureRecords"/>).
/// <para>
/// The number the client knows a colour or a piece by is its row's id. One of Habbo's keeps
/// Habbo's number while that is free, and gets the next free one when the hotel took it first:
/// the record Habbo's file has (<c>habbo_figure_records</c>) remembers the row it became, so the
/// two are never merged. An import reads Habbo's records in the hotel's numbers, then compares
/// each field by field three ways, as a product is: Habbo's new value, Habbo's when last taken in
/// and the hotel's. A record the hotel removed stays removed unless Habbo changes it; one Habbo
/// drops stays. A change records the whole record before and after.
/// </para>
/// <para>
/// A piece of the hotel's own has a name besides (<see cref="PieceNames"/>), which packs call it
/// by; a pack's content that waited for it is given once it is made (<paramref name="retry"/>).
/// </para>
/// </summary>
internal sealed class GamedataFigureService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IOptions<GamedataConfig> config,
    IGamedataFileService files,
    IFigureDataProvider figureData,
    ClientFigureNumbers clientNumbers,
    FigureLibraries libraries,
    HabboReleaseItems habboItems,
    GamedataWriteLock writes,
    TimeProvider time,
    ILogger<GamedataFigureService> logger,
    IPackRetry? retry = null
)
    : HabboMirroredService<
        HabboFigureVersionEntity,
        TurboEntity,
        HabboFigureEntity,
        GamedataFigureService.PlanItem,
        FigureImportPreview
    >(dbCtxFactory, config, writes, time, logger),
        IGamedataFigureService
{
    /// <summary>Whether the import being written gave one of Habbo's pieces a number of its own. Under the write lock.</summary>
    private bool _pieceMoved;

    /// <summary>What a write made that packs may wait for, until its turn is over.</summary>
    private readonly ConcurrentQueue<string> _arrived = new();

    protected override string What => "figure data";

    /// <summary>
    /// Every figure row, and the parts a library draws once more: a library that takes a part
    /// changes what an import would do with Habbo's, without a row being added.
    /// </summary>
    protected override IQueryable<int> OurIds(TurboDbContext dbCtx) =>
        dbCtx
            .FigureColors.Select(x => x.Id)
            .Concat(dbCtx.FigureSetTypes.Select(x => x.Id))
            .Concat(dbCtx.FigureSets.Select(x => x.Id))
            .Concat(dbCtx.FigureParts.Select(x => x.Id))
            .Concat(dbCtx.FigureParts.Where(x => x.Library != null).Select(x => x.Id));

    protected override FigureImportPreview Preview(
        HabboFigureVersionEntity version,
        List<PlanItem> plan,
        IEnumerable<PlanItem> shown,
        bool truncated
    ) =>
        new()
        {
            Version = version.ToSnapshot(),
            Added = Count(plan, FurnitureImportAction.Add),
            Updated = Count(plan, FurnitureImportAction.Update),
            Kept = Count(plan, FurnitureImportAction.Keep),
            Unchanged = Count(plan, null),
            Items =
            [
                .. shown.Select(x => new FigureImportItem
                {
                    Kind = x.Kind,
                    Key = x.Key,
                    HotelKey = x.HotelKey == x.Key ? null : x.HotelKey,
                    Action = x.Action!.Value,
                    Fields = x.Fields,
                }),
            ],
            Truncated = truncated,
        };

    protected override (TurboEntity Row, GamedataChangeEntity Change) AddOurs(PlanItem item) =>
        (
            item.Writer!.Add(item.Kind, item.Record),
            Change(
                GamedataRecordType.Figure,
                item.Kind,
                item.HotelKey,
                null,
                FigureRecords.Json(item.Record)
            )
        );

    protected override GamedataChangeEntity UpdateOurs(PlanItem item, TurboEntity row)
    {
        var current = item.Row!;
        var record = (JsonObject)current.Record.DeepClone();

        foreach (var field in item.Fields.Where(x => !x.Kept))
            record[field.Field] = item.Record[field.Field]?.DeepClone();

        record = FigureRecords.Normalize(item.Kind, record);
        item.Writer!.Update(current, record);

        return Change(
            GamedataRecordType.Figure,
            item.Kind,
            current.Key,
            current.Data,
            FigureRecords.Json(record)
        );
    }

    protected override GamedataChangeEntity? TakeHabbo(
        PlanItem item,
        HabboFigureEntity known,
        int versionId
    )
    {
        var habbo = FigureRecords.Json(item.Habbo);

        if (known.Data == habbo)
            return null;

        var change = Change(GamedataRecordType.HabboFigure, item.Kind, item.Key, known.Data, habbo);

        known.Data = habbo;
        known.HabboFigureVersionEntityId = versionId;

        return change;
    }

    protected override (HabboFigureEntity Row, GamedataChangeEntity Change) AddHabbo(
        PlanItem item,
        int versionId
    )
    {
        var habbo = FigureRecords.Json(item.Habbo);

        _pieceMoved |=
            item.Kind == FigureRecordKind.Set && item.FigureId != Number(item.Kind, item.Habbo);

        return (
            new HabboFigureEntity
            {
                Kind = item.Kind,
                Key = item.Key,
                Data = habbo,
                FigureId = item.FigureId,
                HabboFigureVersionEntityId = versionId,
            },
            Change(GamedataRecordType.HabboFigure, item.Kind, item.Key, null, habbo)
        );
    }

    protected override string ImportSummary(
        HabboFigureVersionEntity version,
        int added,
        int updated,
        int kept
    ) =>
        $"Habbo's figure data ({version.SetCount} pieces, {version.ColorCount} colours): {added} added, {updated} updated, {kept} kept as the hotel has them";

    /// <summary>
    /// After any change: the files the client loads are built again, and figures are checked
    /// against the new data. The figure map goes with the figure data, as a piece that names a
    /// part gives it a row. Once one of Habbo's pieces has a number of its own, Habbo's clothing
    /// furni are read again to name it (<see cref="Furniture.HabboClothingFurni"/>).
    /// </summary>
    protected override void Changed()
    {
        files.Invalidate(GamedataFiles.FIGURE_DATA);
        files.Invalidate(GamedataFiles.FIGURE_MAP);
        figureData.Invalidate();

        if (!_pieceMoved)
            return;

        _pieceMoved = false;
        habboItems.Forget();
    }

    public async Task<FigureSearchResult> SearchAsync(
        FigureRecordKind kind,
        string? group,
        string? query,
        IReadOnlyList<string> has,
        int page,
        CancellationToken ct
    )
    {
        var size = Math.Max(1, Config.TextPageSize);
        var words = (query ?? string.Empty).Trim();
        var dbCtx = await DbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        // The words and the fragments are looked for in a record as its one shape writes it, which
        // no column holds: a kind's records are read (a group's, when one is named - a few
        // hundred of the few thousand there are) and the page is cut from them here.
        IEnumerable<FigureRow> found = await FigureRows
            .ReadAsync(
                dbCtx,
                kind,
                string.IsNullOrWhiteSpace(group) ? null : group.Trim(),
                false,
                ct
            )
            .ConfigureAwait(false);

        if (words.Length > 0)
            found = found.Where(x => Holds(x.Key, words) || Holds(x.Data, words));

        foreach (var field in has)
        {
            var fragments = field.Split('|', StringSplitOptions.RemoveEmptyEntries);

            if (fragments.Length > 0)
                found = found.Where(x => fragments.Any(fragment => Holds(x.Data, fragment)));
        }

        var rows = found
            .OrderBy(x => x.Group.Length)
            .ThenBy(x => x.Group, StringComparer.Ordinal)
            .ThenBy(x => x.Key.Length)
            .ThenBy(x => x.Key, StringComparer.Ordinal)
            .ToList();

        return new FigureSearchResult
        {
            Items = await EntriesAsync(
                    dbCtx,
                    [.. rows.Skip(Math.Max(0, page) * size).Take(size)],
                    ct
                )
                .ConfigureAwait(false),
            Total = rows.Count,
            PageSize = size,
        };
    }

    private static bool Holds(string text, string fragment) =>
        text.Contains(fragment, StringComparison.OrdinalIgnoreCase);

    public async Task<FigureKindsSnapshot> GetKindsAsync(CancellationToken ct)
    {
        var dbCtx = await DbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var kinds = await FigureRows
            .ReadAsync(dbCtx, FigureRecordKind.SetType, null, false, ct)
            .ConfigureAwait(false);
        var counts = (
            await dbCtx
                .FigureSets.AsNoTracking()
                .GroupBy(x => x.Type)
                .Select(x => new { Type = x.Key, Count = x.Count() })
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToDictionary(x => x.Type, x => x.Count, StringComparer.Ordinal);
        var entries = await EntriesAsync(dbCtx, kinds, ct).ConfigureAwait(false);
        var numbers = await NumbersAsync(dbCtx, FigureRecordKind.Set, ct).ConfigureAwait(false);

        return new FigureKindsSnapshot
        {
            Kinds =
            [
                .. entries
                    .OrderBy(x => FigureDataFile.Order(x.Key))
                    .ThenBy(x => x.Key, StringComparer.Ordinal)
                    .Select(x => new FigureKindSnapshot
                    {
                        Entry = x,
                        Pieces = counts.GetValueOrDefault(x.Key),
                    }),
            ],
            NextSetId = numbers.Peek(),
        };
    }

    public Task<FigureEntrySnapshot> SaveAsync(
        FigureRecordKind kind,
        string data,
        PlayerId player,
        CancellationToken ct
    ) => InTurnAsync(() => SaveLockedAsync(kind, data, player, ct), ct);

    private async Task<FigureEntrySnapshot> SaveLockedAsync(
        FigureRecordKind kind,
        string data,
        PlayerId player,
        CancellationToken ct
    )
    {
        var record = Given(kind, data, nameof(data));
        var key = FigureRecords.KeyOf(kind, record);

        await WriteAsync(
                kind,
                new Dictionary<string, JsonObject>(StringComparer.Ordinal) { [key] = record },
                [],
                changes =>
                    $"{(changes[0].Before is null ? "Added" : "Edited")} {Describe(kind, key)}",
                player,
                ct
            )
            .ConfigureAwait(false);

        var dbCtx = await DbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await FigureRows.FindAsync(dbCtx, kind, [key], ct).ConfigureAwait(false);

        return (await EntriesAsync(dbCtx, [rows[key]], ct).ConfigureAwait(false))[0];
    }

    public async Task<FigurePalettesSnapshot> GetPalettesAsync(CancellationToken ct)
    {
        var dbCtx = await DbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var colors = await FigureRows
            .ReadAsync(dbCtx, FigureRecordKind.Color, null, false, ct)
            .ConfigureAwait(false);
        var entries = await EntriesAsync(dbCtx, colors, ct).ConfigureAwait(false);
        var palettes =
            new SortedDictionary<int, List<(FigureEntrySnapshot Entry, FigureColorEntity Color)>>();
        var usedBy = new Dictionary<int, List<string>>();

        foreach (var (row, entry) in colors.Zip(entries))
        {
            var color = (FigureColorEntity)row.Entity;

            if (!palettes.TryGetValue(color.FigurePaletteEntityId, out var held))
                palettes[color.FigurePaletteEntityId] = held = [];

            held.Add((entry, color));
        }

        // A palette a kind names that has no colours yet is still one to fill.
        foreach (
            var type in await dbCtx
                .FigureSetTypes.AsNoTracking()
                .Select(x => new { x.Type, Palette = x.FigurePaletteEntityId })
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
        {
            palettes.TryAdd(type.Palette, []);

            if (!usedBy.TryGetValue(type.Palette, out var types))
                usedBy[type.Palette] = types = [];

            types.Add(type.Type);
        }

        var numbers = await NumbersAsync(dbCtx, FigureRecordKind.Color, ct).ConfigureAwait(false);
        var rows = await dbCtx
            .FigurePalettes.AsNoTracking()
            .Select(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return new FigurePalettesSnapshot
        {
            Palettes =
            [
                .. palettes.Select(x => new FigurePaletteSnapshot
                {
                    Id = x.Key,
                    UsedBy =
                    [
                        .. (usedBy.GetValueOrDefault(x.Key) ?? []).Order(StringComparer.Ordinal),
                    ],
                    Colors =
                    [
                        .. x
                            .Value.OrderBy(c => c.Color.Index)
                            .ThenBy(c => c.Color.Id)
                            .Select(c => c.Entry),
                    ],
                }),
            ],
            NextColorId = numbers.Peek(),
            NextPaletteId = rows.DefaultIfEmpty().Max() + 1,
        };
    }

    public Task<int> SaveBatchAsync(
        FigureRecordKind kind,
        IReadOnlyList<string> save,
        IReadOnlyList<string> delete,
        string summary,
        PlayerId player,
        CancellationToken ct
    ) => InTurnAsync(() => SaveBatchLockedAsync(kind, save, delete, summary, player, ct), ct);

    private Task<int> SaveBatchLockedAsync(
        FigureRecordKind kind,
        IReadOnlyList<string> save,
        IReadOnlyList<string> delete,
        string summary,
        PlayerId player,
        CancellationToken ct
    )
    {
        // Every record is checked before anything is written.
        var records = new Dictionary<string, JsonObject>(StringComparer.Ordinal);

        foreach (var data in save)
        {
            var record = Given(kind, data, nameof(save));
            var key = FigureRecords.KeyOf(kind, record);

            if (!records.TryAdd(key, record))
                throw new ArgumentException($"{Describe(kind, key)} is given twice.", nameof(save));
        }

        return WriteAsync(
            kind,
            records,
            [.. delete.Where(x => !records.ContainsKey(x)).Distinct(StringComparer.Ordinal)],
            changes =>
                string.IsNullOrWhiteSpace(summary)
                    ? $"Edited {changes.Count} figure records"
                    : summary.Trim(),
            player,
            ct
        );
    }

    public Task<ImmutableArray<int>> SavePiecesAsync(
        IReadOnlyList<FigurePieceDraft> pieces,
        string summary,
        PlayerId? player,
        CancellationToken ct
    ) => InTurnAsync(() => SavePiecesLockedAsync(pieces, summary, player, ct), ct);

    private async Task<ImmutableArray<int>> SavePiecesLockedAsync(
        IReadOnlyList<FigurePieceDraft> pieces,
        string summary,
        PlayerId? player,
        CancellationToken ct
    )
    {
        var dbCtx = await DbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        RowNumbers numbers;

        await using (dbCtx.ConfigureAwait(false))
            numbers = await NumbersAsync(dbCtx, FigureRecordKind.Set, ct).ConfigureAwait(false);

        var records = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var ids = ImmutableArray.CreateBuilder<int>(pieces.Count);

        foreach (var piece in pieces)
        {
            var record = Given(FigureRecordKind.Set, piece.Data, nameof(pieces), numbers);
            var key = FigureRecords.KeyOf(FigureRecordKind.Set, record);

            if (!records.TryAdd(key, record))
                throw new ArgumentException(
                    $"{Describe(FigureRecordKind.Set, key)} is given twice.",
                    nameof(pieces)
                );

            if (piece.Name is { } name)
                names[key] = name;

            ids.Add(record[FigureRecords.ID]!.GetValue<int>());
        }

        await WriteAsync(FigureRecordKind.Set, records, [], _ => summary, player, ct, names)
            .ConfigureAwait(false);

        return ids.MoveToImmutable();
    }

    public Task<bool> DeleteAsync(
        FigureRecordKind kind,
        string key,
        PlayerId player,
        CancellationToken ct
    ) =>
        Writes.RunAsync(
            async () =>
                await WriteAsync(
                        kind,
                        new Dictionary<string, JsonObject>(),
                        [key],
                        _ => $"Removed {Describe(kind, key)}",
                        player,
                        ct
                    )
                    .ConfigureAwait(false) > 0,
            ct
        );

    /// <summary>A record staff gave, in its one shape; <see cref="ArgumentException"/> for one that can't be kept.</summary>
    /// <param name="numbers">Where one that names no id takes the next from; null when it has to name one.</param>
    private static JsonObject Given(
        FigureRecordKind kind,
        string data,
        string parameter,
        RowNumbers? numbers = null
    )
    {
        JsonObject record;

        try
        {
            var given = FigureRecords.Parse(data);

            if (numbers is not null && given[FigureRecords.ID] is null)
                given[FigureRecords.ID] = numbers.TakeNext();

            record = FigureRecords.Normalize(kind, given);
        }
        catch (System.Text.Json.JsonException ex)
        {
            throw new ArgumentException("A figure record is a JSON object.", parameter, ex);
        }

        if (FigureRecords.KeyOf(kind, record).Length > HabboFigureEntity.KEY_MAX_LENGTH)
            throw new ArgumentException("That record's key is too long.", parameter);

        if (FigureRowWriter.Refusal(kind, record) is { } refusal)
            throw new ArgumentException(refusal, parameter);

        return record;
    }

    /// <summary>
    /// The records saved and the keys removed, as one change set; how many records changed. Run
    /// under the write lock.
    /// </summary>
    /// <param name="names">What pieces are called, by their key: a new one that is not in it is named for its bundle.</param>
    private async Task<int> WriteAsync(
        FigureRecordKind kind,
        Dictionary<string, JsonObject> records,
        IReadOnlyList<string> removed,
        Func<IReadOnlyList<GamedataChangeEntity>, string> summary,
        PlayerId? player,
        CancellationToken ct,
        IReadOnlyDictionary<string, string>? names = null
    )
    {
        var dbCtx = await DbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await FigureRows
            .FindAsync(dbCtx, kind, [.. records.Keys.Concat(removed)], ct)
            .ConfigureAwait(false);

        if (kind == FigureRecordKind.Color)
            await RefuseColorsElsewhereAsync(
                    dbCtx,
                    [.. records.Where(x => !rows.ContainsKey(x.Key)).Select(x => x.Value)],
                    ct
                )
                .ConfigureAwait(false);

        var parts = await FigurePartBook
            .LoadAsync(dbCtx, tracked: true, ct, numbers: PartNumbers(records.Values))
            .ConfigureAwait(false);
        var writer = await FigureRowWriter.CreateAsync(dbCtx, parts, ct).ConfigureAwait(false);
        var taken =
            kind == FigureRecordKind.Set
                ? await PieceNames
                    .LoadAsync(
                        dbCtx,
                        [.. records.Values.Select(x => x[FigureRecords.ID]!.GetValue<int>())],
                        ct
                    )
                    .ConfigureAwait(false)
                : null;
        var changes = new List<(GamedataChangeEntity Change, TurboEntity Row)>();
        var made = new List<string>();
        var renamed = false;

        foreach (var (key, record) in records)
        {
            var json = FigureRecords.Json(record);
            var name = names?.GetValueOrDefault(key);

            if (!rows.TryGetValue(key, out var row))
            {
                if (Number(kind, record) > RangeOf(kind).Last)
                    throw new ArgumentException(
                        $"{Describe(kind, key)} can't be numbered past {RangeOf(kind).Last}: the hotel's own {RangeOf(kind).What} are numbered {RangeOf(kind).First} to {RangeOf(kind).Last}."
                    );

                var added = writer.Add(kind, record);

                if (added is FigureSetEntity piece)
                {
                    piece.Name = name ?? taken!.TakeFor(record, parts);

                    if (piece.Name is not null)
                        made.Add(piece.Name);
                }

                changes.Add((Change(GamedataRecordType.Figure, kind, key, null, json), added));

                continue;
            }

            if (name is not null && row.Entity is FigureSetEntity held && held.Name != name)
            {
                held.Name = name;
                made.Add(name);
                renamed = true;
            }

            if (row.Data == json)
                continue;

            writer.Update(row, record);
            changes.Add((Change(GamedataRecordType.Figure, kind, key, row.Data, json), row.Entity));
        }

        foreach (var key in removed)
        {
            if (!rows.TryGetValue(key, out var row))
                continue;

            changes.Add((Change(GamedataRecordType.Figure, kind, key, row.Data, null), row.Entity));
            writer.Remove(row);
        }

        // What a piece is called is for packs to name it by: no client file says it, and the
        // history is of what one does.
        if (changes.Count == 0)
        {
            if (renamed)
                await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

            Arrived(made);

            return 0;
        }

        var tx = await dbCtx.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        await using var txScope = tx.ConfigureAwait(false);

        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        // A row made here has its id only now that it is saved.
        foreach (var (change, row) in changes)
            change.RecordId = row.Id;

        var recorded = changes.Select(x => x.Change).ToList();

        dbCtx.GamedataChangeSets.Add(
            GamedataChangeSets.Create(GamedataChangeKind.Edit, summary(recorded), player, recorded)
        );

        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
        await tx.CommitAsync(ct).ConfigureAwait(false);

        Changed();
        Arrived(made);

        return changes.Count;
    }

    /// <summary>What packs wait for that a write under the lock made: said once the lock is let go (<see cref="InTurnAsync"/>).</summary>
    private void Arrived(IEnumerable<string> pieces)
    {
        foreach (var name in pieces)
            _arrived.Enqueue(ContentNames.ClothingPiece(name));
    }

    /// <summary>
    /// A write in its turn among the gamedata's writes. Once it is done and the turn given up,
    /// pack content that waited for a piece it made is given: that may be a figure write of its
    /// own, so it could not run inside this one.
    /// </summary>
    private async Task<T> InTurnAsync<T>(Func<Task<T>> write, CancellationToken ct)
    {
        var result = await Writes.RunAsync(write, ct).ConfigureAwait(false);

        await TellPacksAsync(ct).ConfigureAwait(false);

        return result;
    }

    /// <summary>Habbo's pieces and parts came in: a pack's piece may wait for a part of one.</summary>
    protected override Task ImportedAsync(CancellationToken ct)
    {
        _arrived.Enqueue(ContentNames.HABBO_CLOTHING);

        return TellPacksAsync(ct);
    }

    private async Task TellPacksAsync(CancellationToken ct)
    {
        var arrived = new List<string>();

        while (_arrived.TryDequeue(out var name))
            arrived.Add(name);

        if (retry is not null && arrived.Count > 0)
            await retry.ArrivedAsync(arrived, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// A new colour can't take the number of one in another palette: a figure names a colour by
    /// its number alone, so the number is one of a kind across every palette.
    /// </summary>
    private static async Task RefuseColorsElsewhereAsync(
        TurboDbContext dbCtx,
        List<JsonObject> added,
        CancellationToken ct
    )
    {
        if (added.Count == 0)
            return;

        var ids = added.Select(x => x[FigureRecords.ID]!.GetValue<int>()).ToList();
        var taken = await dbCtx
            .FigureColors.AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .OrderBy(x => x.Id)
            .Select(x => new { x.Id, Palette = x.FigurePaletteEntityId })
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        if (taken is not null)
            throw new ArgumentException(
                $"Colour {taken.Id} is in palette {taken.Palette}: a colour's number is one of a kind across every palette."
            );
    }

    /// <summary>The kind a record is, by the fields only it has: what a change's record says of itself.</summary>
    internal static FigureRecordKind KindOf(JsonObject record) =>
        record.ContainsKey(FigureRecords.HEX) ? FigureRecordKind.Color
        : record.ContainsKey(FigureRecords.PALETTE_ID) ? FigureRecordKind.SetType
        : FigureRecordKind.Set;

    /// <summary>
    /// What an import does with one record, from Habbo's, the hotel's (null: it has none) and
    /// Habbo's last (null: never taken in), all in the hotel's numbers. Each field is decided as
    /// a text is.
    /// </summary>
    internal static (
        FurnitureImportAction? Action,
        ImmutableArray<FurnitureFieldChange> Fields
    ) Decide(FigureRecordKind kind, JsonObject habbo, JsonObject? ours, JsonObject? previous)
    {
        var fields = FigureRecords.Fields(kind);

        if (ours is null)
        {
            if (previous is null)
                return (
                    FurnitureImportAction.Add,
                    [
                        .. fields.Select(x =>
                            Field(x, "null", FigureRecords.FieldJson(habbo, x), false)
                        ),
                    ]
                );

            // The hotel removed it: worth saying only when Habbo changed it since.
            return FigureRecords.Json(habbo) == FigureRecords.Json(previous)
                ? (null, [])
                : (
                    FurnitureImportAction.Keep,
                    [
                        .. fields.Select(x =>
                            Field(x, "null", FigureRecords.FieldJson(habbo, x), true)
                        ),
                    ]
                );
        }

        var changes = ImmutableArray.CreateBuilder<FurnitureFieldChange>();

        foreach (var field in fields)
        {
            var incoming = FigureRecords.FieldJson(habbo, field);
            var current = FigureRecords.FieldJson(ours, field);

            if (incoming == current)
                continue;

            // Never taken in, but the hotel has it: the hotel's own.
            var action = previous is null
                ? FurnitureImportAction.Keep
                : GamedataTextService.Decide(
                    incoming,
                    current,
                    FigureRecords.FieldJson(previous, field)
                );

            if (action is null)
                continue;

            changes.Add(Field(field, current, incoming, action == FurnitureImportAction.Keep));
        }

        return changes.Count == 0 ? (null, [])
            : changes.Any(x => !x.Kept) ? (FurnitureImportAction.Update, changes.ToImmutable())
            : (FurnitureImportAction.Keep, changes.ToImmutable());
    }

    /// <summary>
    /// Habbo's record in the hotel's numbers: its own number made <paramref name="figureId"/>
    /// (null: left as Habbo's), and each part of a piece the number the hotel knows it by.
    /// </summary>
    internal static JsonObject InHotelNumbers(
        FigureRecordKind kind,
        JsonObject habbo,
        int? figureId,
        FigurePartBook parts
    )
    {
        var record = (JsonObject)habbo.DeepClone();

        if (kind == FigureRecordKind.SetType)
            return record;

        if (figureId is { } id)
            record[FigureRecords.ID] = id;

        if (kind != FigureRecordKind.Set)
            return record;

        var named = (record[FigureRecords.PARTS] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var rows = parts.Habbo([.. named.Select(PartOf)]);

        foreach (var (part, row) in named.Zip(rows))
            part[FigureRecords.ID] = row.Number;

        return record;
    }

    private static (string Type, int Number) PartOf(JsonObject part) =>
        (part[FigureRecords.TYPE]!.GetValue<string>(), part[FigureRecords.ID]!.GetValue<int>());

    /// <summary>The numbers of every part these pieces name.</summary>
    private static List<int> PartNumbers(IEnumerable<JsonObject> records) =>
        [
            .. records
                .SelectMany(x => x[FigureRecords.PARTS] as JsonArray ?? [])
                .OfType<JsonObject>()
                .Select(x => PartOf(x).Number)
                .Distinct(),
        ];

    /// <summary>The numbers a new colour or piece can take: none that a row, a record of Habbo's or the client has.</summary>
    private async Task<RowNumbers> NumbersAsync(
        TurboDbContext dbCtx,
        FigureRecordKind kind,
        CancellationToken ct
    )
    {
        var rows =
            kind == FigureRecordKind.Color
                ? dbCtx.FigureColors.AsNoTracking().Select(x => x.Id)
                : dbCtx.FigureSets.AsNoTracking().Select(x => x.Id);
        var held = await dbCtx
            .HabboFigures.AsNoTracking()
            .Where(x => x.Kind == kind && x.FigureId != null)
            .Select(x => x.FigureId!.Value)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return new RowNumbers(
            RangeOf(kind),
            await rows.ToListAsync(ct).ConfigureAwait(false),
            held,
            kind == FigureRecordKind.Color ? clientNumbers.Colors : clientNumbers.Sets
        );
    }

    /// <summary>
    /// The rows as the panel reads them: each with whether it is one of Habbo's, and Habbo's
    /// record of it in the hotel's numbers.
    /// </summary>
    private static async Task<ImmutableArray<FigureEntrySnapshot>> EntriesAsync(
        TurboDbContext dbCtx,
        IReadOnlyCollection<FigureRow> rows,
        CancellationToken ct
    )
    {
        var kinds = rows.Select(x => x.Kind).Distinct().ToList();
        var ids = rows.Where(x => x.Kind != FigureRecordKind.SetType)
            .Select(x => (int?)x.Entity.Id)
            .Distinct()
            .ToList();
        var types = rows.Where(x => x.Kind == FigureRecordKind.SetType).Select(x => x.Key).ToList();
        var known = await dbCtx
            .HabboFigures.AsNoTracking()
            .Where(x =>
                kinds.Contains(x.Kind)
                && (
                    (x.Kind == FigureRecordKind.SetType && types.Contains(x.Key))
                    || (x.Kind != FigureRecordKind.SetType && ids.Contains(x.FigureId))
                )
            )
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var records = known
            .Select(x => (Base: x, Record: Read(x.Data)))
            .Where(x => x.Record is not null)
            .ToList();
        var parts = await FigurePartBook
            .LoadAsync(
                dbCtx,
                tracked: false,
                ct,
                numbers: PartNumbers(
                    records.Where(x => x.Base.Kind == FigureRecordKind.Set).Select(x => x.Record!)
                )
            )
            .ConfigureAwait(false);
        var habbo = new Dictionary<(FigureRecordKind, string), string>();

        foreach (var (row, record) in records)
            habbo.TryAdd(
                (row.Kind, IdentityOf(row.Kind, row.Key, row.FigureId)),
                FigureRecords.Json(InHotelNumbers(row.Kind, record!, row.FigureId, parts))
            );

        // One Habbo's record can't be read of is still Habbo's: its values are just not shown.
        foreach (var row in known)
            habbo.TryAdd((row.Kind, IdentityOf(row.Kind, row.Key, row.FigureId)), row.Data);

        return
        [
            .. rows.Select(x =>
            {
                var from = habbo.TryGetValue(
                    (x.Kind, IdentityOf(x.Kind, x.Key, x.Entity.Id)),
                    out var data
                );

                return new FigureEntrySnapshot
                {
                    Kind = x.Kind,
                    Key = x.Key,
                    Group = x.Group,
                    Data = x.Data,
                    FromHabbo = from,
                    HabboData = from ? data : null,
                };
            }),
        ];
    }

    /// <summary>What a row and Habbo's record of it share: a kind of clothing's type, a colour's or a piece's number in the hotel.</summary>
    private static string IdentityOf(FigureRecordKind kind, string key, int? figureId) =>
        kind == FigureRecordKind.SetType
            ? key
            : (figureId ?? -1).ToString(CultureInfo.InvariantCulture);

    protected override async Task<List<PlanItem>> PlanAsync(
        TurboDbContext dbCtx,
        HabboFigureVersionEntity version,
        bool tracked,
        CancellationToken ct
    )
    {
        // An import gives Habbo's parts their numbers: a library the hotel uploaded before parts
        // were rows keeps its own first.
        if (tracked)
            await libraries.AdoptHeldAsync(ct).ConfigureAwait(false);

        var parts = await FigurePartBook.LoadAsync(dbCtx, tracked, ct).ConfigureAwait(false);
        var writer = tracked
            ? await FigureRowWriter.CreateAsync(dbCtx, parts, ct).ConfigureAwait(false)
            : null;
        var ours = new Dictionary<(FigureRecordKind, string), FigureRow>();

        foreach (var kind in Enum.GetValues<FigureRecordKind>())
        foreach (
            var row in await FigureRows
                .ReadAsync(dbCtx, kind, null, tracked, ct)
                .ConfigureAwait(false)
        )
            ours[(kind, IdentityOf(kind, row.Key, row.Entity.Id))] = row;

        var basesQuery = dbCtx.HabboFigures.AsQueryable();

        if (!tracked)
            basesQuery = basesQuery.AsNoTracking();

        var bases = (await basesQuery.ToListAsync(ct).ConfigureAwait(false)).ToDictionary(x =>
            (x.Kind, x.Key)
        );
        var numbers = new Dictionary<FigureRecordKind, RowNumbers>
        {
            [FigureRecordKind.Color] = Numbers(FigureRecordKind.Color, clientNumbers.Colors),
            [FigureRecordKind.Set] = Numbers(FigureRecordKind.Set, clientNumbers.Sets),
        };
        var plan = new List<PlanItem>();

        // A key twice in Habbo's file: the client keeps the last, and so does the hotel.
        var habbo = FigureDataFile
            .Parse(GamedataBytes.Decompress(version.Content))
            .Select(x => (x.Kind, Key: FigureRecords.KeyOf(x.Kind, x.Record), x.Record))
            .Where(x =>
                x.Key.Length <= HabboFigureEntity.KEY_MAX_LENGTH
                && FigureRowWriter.Refusal(x.Kind, x.Record) is null
            )
            .GroupBy(x => (x.Kind, x.Key))
            .Select(x => x.Last())
            .ToList();

        // A part whose number is taken moves past every number this release names.
        parts.Expect(
            PartNumbers(habbo.Where(x => x.Kind == FigureRecordKind.Set).Select(x => x.Record))
        );

        foreach (var (kind, key, record) in habbo)
        {
            bases.TryGetValue((kind, key), out var known);

            var id = known is null ? Number(kind, record) : known.FigureId;
            var mine = InHotelNumbers(kind, record, id, parts);
            FigureRow? current;

            if (known is not null || kind == FigureRecordKind.SetType)
            {
                ours.TryGetValue((kind, IdentityOf(kind, key, id)), out current);
            }
            else if (numbers[kind].IsFree(id!.Value))
            {
                numbers[kind].Occupy(id.Value);
                current = null;
            }
            else if (
                ours.TryGetValue((kind, IdentityOf(kind, key, id)), out var same)
                && same.Data == FigureRecords.Json(mine)
                && !bases.Values.Any(x => x.Kind == kind && x.FigureId == id)
            )
            {
                // The hotel has this very record under Habbo's number: it is Habbo's from here on.
                current = same;
            }
            else
            {
                // The number is another's: Habbo's record is a row of its own under the next free
                // one of the hotel's range, never laid over what the hotel has there.
                id = numbers[kind].TakeNext();
                mine = InHotelNumbers(kind, record, id, parts);
                current = null;
            }

            // Nearly every record is as the hotel has it (or as it was when the hotel removed it),
            // and is kept in the shape Habbo's is read in: only one that differs is read to say how.
            var unchanged = current is null
                ? known?.Data == FigureRecords.Json(record)
                : current.Data == FigureRecords.Json(mine);
            var (action, fields) = unchanged
                ? (null, [])
                : Decide(
                    kind,
                    mine,
                    current?.Record,
                    known is not null && Read(known.Data) is { } previous
                        ? InHotelNumbers(kind, previous, id, parts)
                        : null
                );

            plan.Add(
                new PlanItem(kind, key, record, mine, id, current, known, action, fields, writer)
            );
        }

        return plan;

        RowNumbers Numbers(FigureRecordKind kind, IReadOnlySet<int> client) =>
            new(
                RangeOf(kind),
                ours.Where(x => x.Key.Item1 == kind).Select(x => x.Value.Entity.Id),
                bases.Values.Where(x => x.Kind == kind).Select(x => x.FigureId).OfType<int>(),
                client
            );
    }

    /// <summary>The hotel's own numbers for a colour or a piece.</summary>
    private static NumberRange RangeOf(FigureRecordKind kind) =>
        kind == FigureRecordKind.Color ? CustomNumbers.CLOTHING_COLORS : CustomNumbers.CLOTHING;

    /// <summary>Habbo's number for a colour or a piece; none for a kind of clothing.</summary>
    private static int? Number(FigureRecordKind kind, JsonObject record) =>
        kind == FigureRecordKind.SetType ? null : record[FigureRecords.ID]!.GetValue<int>();

    /// <summary>A stored record in its one shape; an unreadable one as none, so Habbo's replaces it.</summary>
    private static JsonObject? Read(string data)
    {
        try
        {
            var record = FigureRecords.Parse(data);

            return FigureRecords.Normalize(KindOf(record), record);
        }
        catch (Exception ex) when (ex is ArgumentException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static FurnitureFieldChange Field(
        string key,
        string current,
        string incoming,
        bool kept
    ) =>
        new()
        {
            Field = key,
            Current = current,
            Incoming = incoming,
            Kept = kept,
        };

    /// <param name="recordId">The record's row; 0 for one not saved yet.</param>
    private static GamedataChangeEntity Change(
        GamedataRecordType type,
        FigureRecordKind kind,
        string key,
        string? before,
        string? after,
        int recordId = 0
    ) => GamedataChangeSets.Change(type, Describe(kind, key), before, after, recordId);

    internal static string Describe(FigureRecordKind kind, string key) =>
        kind switch
        {
            FigureRecordKind.Color => $"colour {key}",
            FigureRecordKind.SetType => $"clothing type {key}",
            _ => $"figure set {key}",
        };

    /// <param name="Key">The key Habbo's file gives the record.</param>
    /// <param name="Habbo">The record as Habbo's file has it.</param>
    /// <param name="Record">The record in the hotel's numbers: what the hotel's row is compared with and made from.</param>
    /// <param name="FigureId">The number a colour or a piece has in the hotel; null for a kind of clothing.</param>
    /// <param name="Writer">What writes the plan's rows; null for a plan that is only shown.</param>
    internal sealed record PlanItem(
        FigureRecordKind Kind,
        string Key,
        JsonObject Habbo,
        JsonObject Record,
        int? FigureId,
        FigureRow? Row,
        HabboFigureEntity? Base,
        FurnitureImportAction? Action,
        ImmutableArray<FurnitureFieldChange> Fields,
        FigureRowWriter? Writer
    ) : IHabboImportItem<TurboEntity, HabboFigureEntity>
    {
        public TurboEntity? Current => Row?.Entity;

        /// <summary>The key the record has in the hotel: Habbo's, unless its number was taken.</summary>
        public string HotelKey { get; } = FigureRecords.KeyOf(Kind, Record);
    }
}
