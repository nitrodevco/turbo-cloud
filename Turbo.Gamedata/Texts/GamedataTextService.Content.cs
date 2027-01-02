using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Extensions;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Packs;

namespace Turbo.Gamedata.Texts;

/// <summary>
/// What the texts section (<see cref="TextContentSection"/>) reads and writes: the texts a pack
/// may hold, and a batch of them added or changed as one change set.
/// </summary>
internal sealed partial class GamedataTextService
{
    private const string GONE = "The text is no longer in the hotel.";

    /// <summary>
    /// The texts under one of <paramref name="keys"/> or numbered one of <paramref name="ids"/>,
    /// and, when both are null, the hotel's own: every one that isn't Habbo's as it was last
    /// taken in. What names an effect or a pet of the hotel's own is not listed: its key has
    /// this hotel's number, so the effect's or the pet's item says it.
    /// </summary>
    internal async Task<List<GamedataTextEntity>> HeldAsync(
        IReadOnlyCollection<string>? keys,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    )
    {
        var dbCtx = await DbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var texts = dbCtx.GamedataTexts.AsNoTracking();

        if (keys is null && ids is null)
            texts = texts.Where(x =>
                !dbCtx.HabboTexts.Any(h => h.Key == x.Key && h.Value == x.Value)
            );
        else
        {
            var wanted = (keys ?? []).ToList();
            var numbered = (ids ?? []).ToList();

            texts = texts.Where(x => wanted.Contains(x.Key) || numbered.Contains(x.Id));
        }

        var rows = await texts.OrderBy(x => x.Key).ToListAsync(ct).ConfigureAwait(false);

        if (keys is null && ids is null)
        {
            var effects = await dbCtx
                .AvatarEffects.AsNoTracking()
                .Where(x => x.HabboId == null)
                .Select(x => x.Id)
                .ToListAsync(ct)
                .ConfigureAwait(false);
            var pets = await dbCtx
                .PetTypes.AsNoTracking()
                .Where(x => x.HabboId == null)
                .Select(x => x.Id)
                .ToListAsync(ct)
                .ConfigureAwait(false);
            var said = effects
                .SelectMany(x =>
                    new[] { GamedataTextKeys.Effect(x), GamedataTextKeys.EffectDescription(x) }
                )
                .Concat(pets.Select(GamedataTextKeys.PetType))
                .ToHashSet(StringComparer.Ordinal);
            var breeds = pets.Select(GamedataTextKeys.PetBreeds).ToList();

            rows.RemoveAll(x =>
                said.Contains(x.Key)
                || breeds.Exists(breed => x.Key.StartsWith(breed, StringComparison.Ordinal))
            );
        }

        return rows;
    }

    /// <summary>
    /// Writes a pack's texts, each over the row it names or as a new one, as one change set by
    /// the staff member behind the install. One the client's file can't hold is refused and the
    /// others are saved. On a dry run nothing is.
    /// </summary>
    internal Task<ImmutableArray<ContentWritten>> WriteContentAsync(
        ImmutableArray<(string Key, int? Id, string Value)> texts,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => Writes.RunAsync(() => WriteContentLockedAsync(texts, actor, dryRun, ct), ct);

    private async Task<ImmutableArray<ContentWritten>> WriteContentLockedAsync(
        ImmutableArray<(string Key, int? Id, string Value)> texts,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        var dbCtx = await DbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var ids = texts.Select(x => x.Id).OfType<int>().ToList();
        var rows = await dbCtx
            .GamedataTexts.Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct)
            .ConfigureAwait(false);
        var refusals = new Dictionary<string, string>(StringComparer.Ordinal);
        var saved = new List<(GamedataTextEntity Row, string? Before)>();

        foreach (var (key, id, value) in texts)
        {
            if (ProblemOf(key, value) is { } problem)
                refusals[key] = problem;
            else if (id is not { } known)
                saved.Add((new GamedataTextEntity { Key = key, Value = value }, null));
            else if (rows.TryGetValue(known, out var row))
            {
                saved.Add((row, row.Value));
                row.Value = value;
            }
            else
                refusals[key] = GONE;
        }

        if (!dryRun && saved.Count > 0)
        {
            dbCtx.GamedataTexts.AddRange(saved.Where(x => x.Before is null).Select(x => x.Row));

            // The rows first, so the changes can name their ids; both or neither.
            var transaction = await dbCtx.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            await using var transactionScope = transaction.ConfigureAwait(false);

            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

            dbCtx.GamedataChangeSets.Add(
                GamedataChangeSets.Create(
                    GamedataChangeKind.Edit,
                    $"{saved.Count} texts from the pack {actor.PackKey}",
                    actor.Player.Value > 0 ? actor.Player : null,
                    [
                        .. saved.Select(x =>
                            Change(
                                GamedataRecordType.Text,
                                x.Row.Key,
                                x.Before,
                                x.Row.Value,
                                x.Row.Id
                            )
                        ),
                    ]
                )
            );

            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            Changed();
        }

        var written = saved.ToDictionary(x => x.Row.Key, x => x.Row.Id, StringComparer.Ordinal);

        return
        [
            .. texts.Select(x =>
                refusals.TryGetValue(x.Key, out var refusal)
                    ? ContentWritten.Refused(x.Key, refusal)
                    // A new one of a plan has no id.
                    : ContentWritten.Done(
                        x.Key,
                        written[x.Key] is > 0 and var id
                            ? id.ToString(CultureInfo.InvariantCulture)
                            : string.Empty
                    )
            ),
        ];
    }

    /// <summary>Why the client's file can't hold the text as it is; null when it can.</summary>
    private static string? ProblemOf(string key, string value)
    {
        try
        {
            CheckKey(key);
            CheckValue(value);

            return null;
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
    }
}
