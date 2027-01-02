using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Assets;
using Turbo.Assets.Conversion;
using Turbo.Assets.Nitro;
using Turbo.Database.Context;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata.Furniture;
using Turbo.Habbo.Files;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;

namespace Turbo.Gamedata.Figures;

/// <summary>
/// Clothing made from the hotel's own bundles (<see cref="IGamedataClothingService"/>). A part is
/// known by the number the bundle's file has for it, and the hotel gives it one of its own as the
/// bundle is kept (<see cref="FigureLibraries"/>): a piece made here is given by the file's numbers,
/// which staff saw before anything was kept, and saved by the hotel's.
/// </summary>
internal sealed partial class GamedataClothingService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IAssetBundleStore store,
    IGamedataFigureService figures,
    IGamedataFurnitureService furniture,
    ILogger<GamedataClothingService> logger
) : IGamedataClothingService
{
    private const char SET_SEPARATOR = ',';

    public async Task<ClothingBundleSnapshot> ReadAsync(
        string name,
        byte[] bundle,
        CancellationToken ct
    )
    {
        NitroBundle library;
        List<(string Type, int Number)> parts;

        try
        {
            library = NitroBundle.Read(bundle);
            // A layer after the other, each with its types as the file has them.
            parts = [.. FigureLibraryParts.Read(library, name).OrderBy(x => x.Number)];
        }
        catch (Exception ex) when (ex is AssetFormatException or JsonException)
        {
            throw new ArgumentException($"The bundle {name} can't be read: {ex.Message}", ex);
        }

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await RowsAsync(dbCtx, [name], ct).ConfigureAwait(false);
        var ids = rows.Select(x => x.Id).ToList();
        var uses = await dbCtx
            .FigureSetParts.AsNoTracking()
            .Where(x => ids.Contains(x.FigurePartEntityId))
            .Select(x => new { Piece = x.FigureSetEntityId, Part = x.FigurePartEntityId })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var used = uses.Select(x => x.Part).ToHashSet();
        var layers = parts.Select(x => x.Number).Distinct().ToList();
        var found = parts.Select(x => Find(rows, name, x.Type, x.Number)).ToList();

        return new ClothingBundleSnapshot
        {
            Name = name,
            Kind = ClothingGuess.KindOf(name, [.. parts.Select(x => x.Type)]),
            Gender = ClothingGuess.GenderOf(name),
            Parts =
            [
                .. parts.Zip(found, (part, row) =>
                    new ClothingBundlePart
                    {
                        Type = part.Type,
                        Number = part.Number,
                        Color = ClothingGuess.ColorOf(layers.IndexOf(part.Number)),
                        IsNew = rows.Count > 0 && row is null,
                    }
                ),
            ],
            Lost =
            [
                .. rows.Where(x => used.Contains(x.Id) && !found.Contains(x))
                    .OrderBy(x => x.Number)
                    .Select(x => new ClothingBundlePart
                    {
                        Type = x.Type,
                        Number = x.Number,
                        Color = 0,
                        IsNew = false,
                    }),
            ],
            Pieces = [.. uses.Select(x => x.Piece).Distinct().Order()],
            Picture = Draw(library, name, parts),
            Layers =
            [
                .. layers
                    .Select(x =>
                        (
                            Number: x,
                            Image: Draw(library, name, [.. parts.Where(p => p.Number == x)])
                        )
                    )
                    .Where(x => x.Image is not null)
                    .Select(x => new ClothingLayerPicture(x.Number, x.Image!)),
            ],
        };
    }

    public async Task<ClothingBundleSnapshot?> GetAsync(string name, CancellationToken ct)
    {
        if (!store.IsValidName(name))
            return null;

        var path = store.FullPathOf(AssetBundleKind.Figure, name);

        return File.Exists(path)
            ? await ReadAsync(
                    name,
                    await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false),
                    ct
                )
                .ConfigureAwait(false)
            : null;
    }

    public async Task<ImmutableArray<string>> ListUnwornAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return
        [
            .. await dbCtx
                .AssetBundles.AsNoTracking()
                .Where(x =>
                    x.Kind == AssetBundleKind.Figure
                    && x.Source == AssetBundleSource.Upload
                    && x.Hash != null
                    && dbCtx.FigureParts.Any(p => p.Library == x.Name)
                    && !dbCtx.FigureSetParts.Any(p => p.Part!.Library == x.Name)
                )
                .OrderBy(x => x.Name)
                .Select(x => x.Name)
                .ToListAsync(ct)
                .ConfigureAwait(false),
        ];
    }

    public async Task<ImmutableArray<int>> MakeAsync(
        IReadOnlyList<ClothingPieceDraft> pieces,
        int? furnitureId,
        PlayerId player,
        CancellationToken ct
    )
    {
        if (pieces.Count == 0)
            throw new ArgumentException("Name a piece to make.", nameof(pieces));

        var owned = pieces.Count(x => x.PieceId is null && x.Owned);
        List<string> records;
        JsonObject? giver = null;

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);

        await using (dbCtx.ConfigureAwait(false))
        {
            records = await RecordsAsync(dbCtx, pieces, ct).ConfigureAwait(false);

            if (furnitureId is { } id)
            {
                if (owned == 0)
                    throw new ArgumentException(
                        "A clothing furni gives only what its owner alone may wear.",
                        nameof(furnitureId)
                    );

                giver = await GiverAsync(dbCtx, id, owned, ct).ConfigureAwait(false);
            }
        }

        var bundles = string.Join(
            ", ",
            pieces.Select(x => x.Bundle).Distinct(StringComparer.Ordinal)
        );
        var ids = await figures
            .SavePiecesAsync(
                [.. records.Select(x => new FigurePieceDraft(x))],
                $"Made clothing of {bundles}",
                player,
                ct
            )
            .ConfigureAwait(false);

        logger.LogInformation(
            "Player {PlayerId} made the clothing {Pieces} of {Bundles}",
            player.Value,
            string.Join(", ", ids),
            bundles
        );

        if (giver is not null)
        {
            var given = ids.Where((_, i) => pieces[i].PieceId is null && pieces[i].Owned)
                .Select(x => x.ToString(CultureInfo.InvariantCulture));
            var already = giver[FurnitureRecords.CUSTOM_PARAMS_KEY]!.GetValue<string>();

            giver[FurnitureRecords.CUSTOM_PARAMS_KEY] = string.Join(
                SET_SEPARATOR,
                already.Length == 0 ? given : given.Prepend(already)
            );
            await furniture
                .UpdateDefinitionAsync(furnitureId!.Value, giver, player, ct)
                .ConfigureAwait(false);
        }

        return ids;
    }

    /// <summary>Each piece's record with its parts under the hotel's numbers: a new one without an id, one added to with its own.</summary>
    private static async Task<List<string>> RecordsAsync(
        TurboDbContext dbCtx,
        IReadOnlyList<ClothingPieceDraft> pieces,
        CancellationToken ct
    )
    {
        var rows = await RowsAsync(dbCtx, [.. pieces.Select(x => x.Bundle).Distinct()], ct)
            .ConfigureAwait(false);
        var held = await FigureRows
            .FindAsync(
                dbCtx,
                FigureRecordKind.Set,
                [
                    .. pieces
                        .Select(x => x.PieceId)
                        .OfType<int>()
                        .Distinct()
                        .Select(x => x.ToString(CultureInfo.InvariantCulture)),
                ],
                ct
            )
            .ConfigureAwait(false);

        return
        [
            .. pieces.Select(piece =>
            {
                if (piece.Parts.Length == 0)
                    throw new ArgumentException($"The piece of {piece.Bundle} has no parts.");

                JsonObject record;

                if (piece.PieceId is not { } id)
                    record = new JsonObject
                    {
                        [FigureRecords.TYPE] = piece.Kind,
                        [FigureRecords.GENDER] = piece.Gender,
                        [FigureRecords.CLUB] = piece.Club,
                        [FigureRecords.COLORABLE] = false,
                        [FigureRecords.SELECTABLE] = true,
                        [FigureRecords.PRESELECTABLE] = false,
                        [FigureRecords.SELLABLE] = piece.Owned,
                        [FigureRecords.PARTS] = new JsonArray(),
                        [FigureRecords.HIDDEN_LAYERS] = new JsonArray([
                            .. piece.Hides.Select(x => (JsonNode)x),
                        ]),
                    };
                else if (held.TryGetValue(id.ToString(CultureInfo.InvariantCulture), out var row))
                    record = (JsonObject)row.Record.DeepClone();
                else
                    throw new ArgumentException($"The hotel has no piece {id}.");

                AddParts(record, piece, rows);

                return FigureRecords.Json(record);
            }),
        ];
    }

    /// <summary>
    /// Adds the piece's parts to its record as Habbo's are: each with its place among those of its
    /// type, and coloured by one of the colours the piece is given or by none.
    /// </summary>
    private static void AddParts(
        JsonObject record,
        ClothingPieceDraft piece,
        List<FigurePartEntity> rows
    )
    {
        var parts = (JsonArray)record[FigureRecords.PARTS]!;
        var places = parts
            .OfType<JsonObject>()
            .GroupBy(x => x[FigureRecords.TYPE]!.GetValue<string>(), StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => x.Count(), StringComparer.Ordinal);

        foreach (var part in piece.Parts)
        {
            var row = Find(rows, piece.Bundle, part.Type, part.Number)
                ?? throw new ArgumentException(
                    $"The hotel's bundle {piece.Bundle} draws no part {part.Type} {part.Number}."
                );
            var place = places.GetValueOrDefault(part.Type);

            places[part.Type] = place + 1;
            parts.Add(
                (JsonNode)
                    new JsonObject
                    {
                        [FigureRecords.ID] = row.Number,
                        [FigureRecords.TYPE] = part.Type,
                        [FigureRecords.COLORABLE] = part.Color > 0,
                        [FigureRecords.INDEX] = place,
                        [FigureRecords.COLOR_INDEX] = Math.Max(0, part.Color),
                    }
            );

            if (part.Color > 0)
                record[FigureRecords.COLORABLE] = true;
        }
    }

    /// <summary>
    /// What makes the furni one that gives clothing: a clothing furni stays one and gives what it
    /// gives already, and plain furniture becomes one. Anything else already does something else.
    /// </summary>
    private static async Task<JsonObject> GiverAsync(
        TurboDbContext dbCtx,
        int furnitureId,
        int added,
        CancellationToken ct
    )
    {
        var furni = await dbCtx
            .FurnitureDefinitions.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == furnitureId, ct)
            .ConfigureAwait(false)
            ?? throw new ArgumentException($"The hotel has no furni {furnitureId}.");

        if (furni.ProductType != ProductType.Floor)
            throw new ArgumentException(
                $"{furni.Name} is a wall item: a clothing furni stands on the floor."
            );

        var gives = furni.FurniCategory == FurnitureCategory.FigurePurchasableSet;
        var custom = furni.CustomParams?.Trim() ?? string.Empty;

        if (!gives && (custom.Length > 0 || !DefaultFurnitureLogic.IsDefault(furni.Logic)))
            throw new ArgumentException(
                $"{furni.Name} does something else already: give the clothing with a clothing furni, or with plain furniture."
            );

        // Each number, with what separates it from the one before.
        var room =
            added * (CustomNumbers.CLOTHING.Last.ToString(CultureInfo.InvariantCulture).Length + 1);

        if (custom.Length + room > FurnitureDefinitionEntity.CUSTOM_PARAMS_MAX_LENGTH)
            throw new ArgumentException(
                $"{furni.Name} gives as many pieces as one furni can: make another."
            );

        return new JsonObject
        {
            [FurnitureRecords.SPECIAL_TYPE_KEY] = (int)FurnitureCategory.FigurePurchasableSet,
            [FurnitureRecords.LOGIC_KEY] = PurchasableClothing.LOGIC_NAME,
            [FurnitureRecords.CUSTOM_PARAMS_KEY] = custom,
        };
    }

    private static Task<List<FigurePartEntity>> RowsAsync(
        TurboDbContext dbCtx,
        IReadOnlyCollection<string> libraries,
        CancellationToken ct
    ) =>
        dbCtx
            .FigureParts.AsNoTracking()
            .Where(x => x.Library != null && libraries.Contains(x.Library))
            .ToListAsync(ct);

    /// <summary>
    /// The row of a part as a file of the library names it, as keeping the file finds it
    /// (<see cref="FigurePartBook.KeepUpload"/>): by the number the hotel gave it, by the one it first
    /// came with, or by Habbo's.
    /// </summary>
    private static FigurePartEntity? Find(
        List<FigurePartEntity> rows,
        string library,
        string type,
        int number
    )
    {
        var mine = rows.Where(x =>
                x.Type == type
                && string.Equals(x.Library, library, StringComparison.OrdinalIgnoreCase)
            )
            .ToList();

        return mine.Find(x => x.Number == number)
            ?? mine.Find(x => x.FileId == number)
            ?? mine.Find(x => x.HabboId == number);
    }

    private byte[]? Draw(
        NitroBundle library,
        string name,
        IReadOnlyCollection<(string Type, int Number)> parts
    )
    {
        try
        {
            return FigureLibraryPicture.Draw(library, name, parts)?.EncodePng();
        }
        catch (AssetFormatException ex)
        {
            logger.LogWarning(
                ex,
                "The clothing bundle {Name} has no picture that can be drawn",
                name
            );

            return null;
        }
    }
}
