using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Context;
using Turbo.Database.Entities.Gamedata;
using Turbo.Habbo.Files;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Packs;

namespace Turbo.Gamedata.Figures;

/// <summary>
/// What the clothing section (<see cref="ClothingContentSection"/>) reads and writes: the hotel's
/// own pieces, by the name each has, and a batch of a pack's made or changed as one change set in
/// the clothing's history.
/// </summary>
internal sealed partial class GamedataClothingService
{
    private const string GONE = "The piece it was is gone.";

    /// <summary>
    /// The pieces a pack may hold, each with its number: those called one of
    /// <paramref name="names"/> or numbered one of <paramref name="ids"/>, and, when both are
    /// null, every one of the hotel's own that a pack can say whole
    /// (<see cref="ClothingContentItems.CanHold"/>).
    /// </summary>
    internal async Task<IReadOnlyList<(int Id, ClothingContentItem Item)>> HeldPiecesAsync(
        IReadOnlyCollection<string>? names,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var all = names is null && ids is null;
        var query = dbCtx.FigureSets.AsNoTracking().Where(x => x.Name != null);

        if (!all)
        {
            var named = names ?? [];
            var numbered = ids ?? [];

            query = query.Where(x => named.Contains(x.Name) || numbered.Contains(x.Id));
        }

        return
        [
            .. (
                await FigureRows
                    .WithParts(query.OrderBy(x => x.Name))
                    .ToListAsync(ct)
                    .ConfigureAwait(false)
            )
                .Where(x => !all || ClothingContentItems.CanHold(x))
                .Select(x => (x.Id, ClothingContentItems.Of(x))),
        ];
    }

    /// <summary>The parts each item names that the hotel has not, as <see cref="ContentNames"/> names them, by the item's key.</summary>
    internal async Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingPartsAsync(
        IReadOnlyCollection<ClothingContentItem> items,
        CancellationToken ct
    )
    {
        if (items.Count == 0)
            return ImmutableDictionary<string, ImmutableArray<string>>.Empty;

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var parts = await PartsAsync(dbCtx, items, ct).ConfigureAwait(false);

        return items
            .Select(item =>
                (
                    Key: item.Key!,
                    Missing: item.Parts!.Where(x => Find(parts, x) is null)
                        .Select(x =>
                            x.Bundle is { } bundle
                                ? ContentNames.ClothingPart(bundle, x.Type!, x.Number!.Value)
                                : ContentNames.HABBO_CLOTHING
                        )
                        .Distinct(StringComparer.Ordinal)
                        .ToImmutableArray()
                )
            )
            .Where(x => !x.Missing.IsEmpty)
            .ToImmutableDictionary(x => x.Key, x => x.Missing, StringComparer.Ordinal);
    }

    /// <summary>
    /// Makes or changes each piece as its item says: an item without an id is a new piece, which
    /// takes the next of the hotel's own numbers, and one with an id changes that piece, which
    /// keeps its number. Each answers the piece it is, or why not, in <paramref name="items"/>'
    /// order. One change set, which rolls back as a whole; on a dry run nothing is written.
    /// </summary>
    internal async Task<ImmutableArray<ContentWritten>> GivePiecesAsync(
        IReadOnlyList<(string Key, int? Id, ClothingContentItem Item)> items,
        ContentBatch batch,
        CancellationToken ct
    )
    {
        var answers = new ContentWritten[items.Count];
        var given = new List<(int Index, FigurePieceDraft Piece)>();
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);

        await using (dbCtx.ConfigureAwait(false))
        {
            var parts = await PartsAsync(dbCtx, [.. items.Select(x => x.Item)], ct)
                .ConfigureAwait(false);
            var kinds = (
                await dbCtx
                    .FigureSetTypes.AsNoTracking()
                    .Select(x => x.Type)
                    .ToListAsync(ct)
                    .ConfigureAwait(false)
            ).ToHashSet(StringComparer.Ordinal);
            var keys = items.Select(x => x.Key).ToList();
            var ids = items.Select(x => x.Id).OfType<int>().ToList();
            var held = await dbCtx
                .FigureSets.AsNoTracking()
                .Where(x => x.Name != null && (keys.Contains(x.Name) || ids.Contains(x.Id)))
                .ToDictionaryAsync(x => x.Id, x => x.Name!, ct)
                .ConfigureAwait(false);
            var named = held.ToDictionary(
                x => x.Value,
                x => x.Key,
                StringComparer.OrdinalIgnoreCase
            );

            for (var i = 0; i < items.Count; i++)
            {
                var (key, id, item) = items[i];

                if (Refusal(key, id, item) is { } refusal)
                    answers[i] = ContentWritten.Refused(key, refusal);
                else
                    given.Add(
                        (
                            i,
                            new FigurePieceDraft(
                                FigureRecords.Json(
                                    ClothingContentItems.Record(item, id, x =>
                                        Find(parts, x)!.Number
                                    )
                                ),
                                key
                            )
                        )
                    );
            }

            string? Refusal(string key, int? id, ClothingContentItem item)
            {
                if (id is { } target && !held.ContainsKey(target))
                    return GONE;

                // The pack's row was renamed by nobody: another piece took the name meanwhile.
                if (named.TryGetValue(key, out var other) && other != id)
                    return $"The hotel has another piece called {key}.";

                if (!kinds.Contains(item.Type!))
                    return $"The hotel has no kind of clothing called {item.Type}.";

                if (
                    item.Parts!.FirstOrDefault(x =>
                        x.Bundle is { } bundle
                        && batch.IsHotelsOwn(
                            PackBundles.SECTION,
                            PackBundles.KeyOf(PackBundles.CLOTHING, bundle)
                        )
                    ) is
                    { } foreign
                )
                    return $"The hotel has a clothing bundle {foreign.Bundle} of its own, which this piece is not drawn for. Take the pack's to have the piece.";

                return item.Parts!.FirstOrDefault(x => Find(parts, x) is null) is { } missing
                    ? $"The hotel has no part {missing.Type} {missing.Number ?? missing.Habbo} of {missing.Bundle ?? "Habbo's"}."
                    : null;
            }
        }

        if (batch.DryRun)
        {
            foreach (var (index, _) in given)
                // A dry run has no number for a piece it would make.
                answers[index] = items[index].Id is { } id
                    ? ContentWritten.Done(items[index].Key, id)
                    : ContentWritten.Done(items[index].Key, string.Empty);

            return [.. answers];
        }

        if (given.Count == 0)
            return [.. answers];

        var summary = $"{given.Count} pieces of clothing from the pack {batch.Actor.PackKey}";

        try
        {
            var ids = await figures
                .SavePiecesAsync(
                    [.. given.Select(x => x.Piece)],
                    summary,
                    batch.Actor.Player.Value > 0 ? batch.Actor.Player : null,
                    ct
                )
                .ConfigureAwait(false);

            foreach (var ((index, _), id) in given.Zip(ids))
                answers[index] = ContentWritten.Done(items[index].Key, id);

            logger.LogInformation(
                "{Summary} (player {PlayerId})",
                summary,
                batch.Actor.Player.Value
            );
        }
        catch (ArgumentException ex)
        {
            // None is saved without the others: the hotel's numbers for pieces ran out.
            foreach (var (index, _) in given)
                answers[index] = ContentWritten.Refused(items[index].Key, ex.Message);
        }

        return [.. answers];
    }

    /// <summary>Every part the items' parts may be: those of the bundles they name, and those of Habbo's numbers.</summary>
    private static async Task<List<FigurePartEntity>> PartsAsync(
        TurboDbContext dbCtx,
        IReadOnlyCollection<ClothingContentItem> items,
        CancellationToken ct
    )
    {
        var parts = items.SelectMany(x => x.Parts!).ToList();
        var bundles = parts.Select(x => x.Bundle).OfType<string>().Distinct().ToList();
        var habbo = parts.Select(x => x.Habbo).OfType<int>().Distinct().ToList();

        return await dbCtx
            .FigureParts.AsNoTracking()
            .Where(x =>
                (x.Library != null && bundles.Contains(x.Library))
                || (x.HabboId != null && habbo.Contains(x.HabboId.Value))
            )
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The hotel's row of a part as a pack names it: one of Habbo's by Habbo's number, and a
    /// bundle's by the number its file came with, or by the hotel's for one that came with none.
    /// </summary>
    private static FigurePartEntity? Find(List<FigurePartEntity> rows, ClothingContentPart part) =>
        part.Habbo is { } habbo
            ? rows.Find(x => x.Type == part.Type && x.HabboId == habbo)
            : rows.Find(x => IsOf(x, part) && x.FileId == part.Number)
                ?? rows.Find(x => IsOf(x, part) && x.FileId is null && x.Number == part.Number);

    private static bool IsOf(FigurePartEntity row, ClothingContentPart part) =>
        row.Type == part.Type
        && string.Equals(row.Library, part.Bundle, StringComparison.OrdinalIgnoreCase);
}
