using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Furniture;
using Turbo.Gamedata.Furniture.Behaviours;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players;

namespace Turbo.Gamedata.Furniture;

/// <summary>
/// What the furniture section (<see cref="FurnitureContentSection"/>) reads and writes: the
/// definitions a pack may hold, a batch of them made or changed as one change set in the
/// furniture's history. Habbo's furni are
/// Habbo's releases' to bring: a pack adds furni, and none of these writes one of Habbo's.
/// </summary>
internal sealed partial class GamedataFurnitureService
{
    /// <summary>
    /// The floor and wall definitions a pack may hold: those of one of <paramref name="named"/>
    /// or numbered one of <paramref name="ids"/>, and, when both are null, the hotel's own:
    /// every one Habbo's releases have no furni for.
    /// </summary>
    internal async Task<List<FurnitureDefinitionEntity>> HeldDefinitionsAsync(
        IReadOnlyCollection<(ProductType Type, string ClassName)>? named,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var query = dbCtx
            .FurnitureDefinitions.AsNoTracking()
            .Where(x => x.ProductType == ProductType.Floor || x.ProductType == ProductType.Wall);

        if (named is null && ids is null)
            return await query
                .Where(x =>
                    !dbCtx.HabboFurniture.Any(h =>
                        h.ProductType == x.ProductType && h.ClassName == x.Name
                    )
                )
                .OrderBy(x => x.Name)
                .ThenBy(x => x.Id)
                .ToListAsync(ct)
                .ConfigureAwait(false);

        var wanted = (named ?? []).ToHashSet();
        var names = wanted.Select(x => x.ClassName).Distinct(StringComparer.Ordinal).ToArray();
        var numbered = (ids ?? []).ToHashSet();

        return
        [
            .. (
                await query
                    .Where(x => names.Contains(x.Name) || numbered.Contains(x.Id))
                    .OrderBy(x => x.Id)
                    .ToListAsync(ct)
                    .ConfigureAwait(false)
            )
                // The database's collation folds case; a classname is told apart exactly.
                .Where(x => numbered.Contains(x.Id) || wanted.Contains((x.ProductType, x.Name))),
        ];
    }

    /// <summary>
    /// Makes or changes each definition as its item says (<see cref="FurnitureContentItems"/>):
    /// an item without an id is a new definition, which takes what a pack or the server says that
    /// furni does as any new definition; one with an id changes that definition to the item,
    /// every field the item leaves out back to a plain definition's. Each answers the
    /// definition it is, or why not, in <paramref name="items"/>' order: Habbo has a furni of
    /// the name, another definition has it, or its kind can't run the logic. One change set,
    /// which rolls back as a whole; on a dry run nothing is written.
    /// </summary>
    internal Task<ImmutableArray<ContentWritten>> GiveDefinitionsAsync(
        IReadOnlyList<(string Key, int? Id, JsonObject Item)> items,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => InTurnAsync(() => GiveDefinitionsLockedAsync(items, actor, dryRun, ct), ct);

    private async Task<ImmutableArray<ContentWritten>> GiveDefinitionsLockedAsync(
        IReadOnlyList<(string Key, int? Id, JsonObject Item)> items,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        var behaviourSet = await behaviours.GetAsync(ct).ConfigureAwait(false);
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var numbers = await FurnitureNumbers.LoadAsync(dbCtx, ct).ConfigureAwait(false);
        var names = items
            .Select(x => FurnitureContentItems.ClassNameOf(x.Item))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var ids = items.Select(x => x.Id).OfType<int>().ToArray();
        var found = await dbCtx
            .FurnitureDefinitions.Where(x => names.Contains(x.Name) || ids.Contains(x.Id))
            .OrderBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var byId = found.ToDictionary(x => x.Id);
        var taken = found.Select(x => (x.ProductType, x.Name)).ToHashSet();
        var habbo = (
            await dbCtx
                .HabboFurniture.AsNoTracking()
                .Where(x => names.Contains(x.ClassName))
                .Select(x => new { x.ProductType, x.ClassName })
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            .Select(x => (x.ProductType, x.ClassName))
            .ToHashSet();

        var answers = new ContentWritten[items.Count];
        var made = new List<(int Index, FurnitureDefinitionEntity Definition)>();
        List<GamedataChangeEntity> changes = [];

        for (var i = 0; i < items.Count; i++)
        {
            var (key, id, item) = items[i];
            FurnitureDefinitionEntity wanted;

            try
            {
                wanted = FurnitureContentItems.Definition(item);
            }
            catch (ArgumentException ex)
            {
                answers[i] = ContentWritten.Refused(key, ex.Message);
                continue;
            }

            var identity = (wanted.ProductType, wanted.Name);

            if (habbo.Contains(identity))
            {
                answers[i] = ContentWritten.Refused(
                    key,
                    $"Habbo has a {Kind(wanted)} furni called {wanted.Name}: a pack adds furni and never replaces Habbo's."
                );
                continue;
            }

            if (LogicKindProblem(wanted.Logic, wanted.ProductType) is { } problem)
            {
                answers[i] = ContentWritten.Refused(key, problem);
                continue;
            }

            if (id is null)
            {
                if (!taken.Add(identity))
                {
                    answers[i] = ContentWritten.Refused(
                        key,
                        $"Another {Kind(wanted)} definition is called {wanted.Name}."
                    );
                    continue;
                }

                wanted.SpriteId = numbers.TakeNext(wanted.ProductType);
                FurnitureBehaviourApplier.Apply(wanted, behaviourSet);
                made.Add((i, wanted));
                // A dry run has no id for a definition it would make.
                answers[i] = ContentWritten.Done(key, string.Empty);
                continue;
            }

            if (
                !byId.TryGetValue(id.Value, out var definition)
                || definition.ProductType != wanted.ProductType
            )
            {
                answers[i] = ContentWritten.Refused(key, GONE);
                continue;
            }

            // Staff renamed it since: it takes the item's classname back, unless that is taken.
            if (definition.Name != wanted.Name && !taken.Add(identity))
            {
                answers[i] = ContentWritten.Refused(
                    key,
                    $"Another {Kind(wanted)} definition is called {wanted.Name}."
                );
                continue;
            }

            if (
                Change(definition, wanted, FurnitureContentItems.ExtraDataOf(item), behaviourSet) is
                { } change
            )
                changes.Add(change);

            answers[i] = ContentWritten.Done(key, TargetOf(definition.Id));
        }

        if (dryRun || (made.Count == 0 && changes.Count == 0))
            return [.. answers];

        var tx = await dbCtx.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        await using var txScope = tx.ConfigureAwait(false);

        // Saved first: a made definition's change names it by the id the hotel gives it.
        dbCtx.FurnitureDefinitions.AddRange(made.Select(x => x.Definition));
        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        changes.AddRange(
            made.Select(x =>
                GamedataChangeSets.Change(
                    GamedataRecordType.FurnitureDefinition,
                    x.Definition.Name,
                    null,
                    FurnitureRecords.Created(x.Definition).ToJsonString(),
                    x.Definition.Id
                )
            )
        );

        var summary = $"{changes.Count} furniture from the pack {actor.PackKey}";

        dbCtx.GamedataChangeSets.Add(
            GamedataChangeSets.Create(GamedataChangeKind.Edit, summary, PlayerOf(actor), changes)
        );

        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
        await tx.CommitAsync(ct).ConfigureAwait(false);

        logger.LogInformation("{Summary} (player {PlayerId})", summary, actor.Player.Value);

        foreach (var (index, definition) in made)
        {
            answers[index] = ContentWritten.Done(items[index].Key, TargetOf(definition.Id));
            _made.Enqueue(definition.Name);
        }

        await AfterWriteAsync(ct).ConfigureAwait(false);

        return [.. answers];
    }

    /// <summary>
    /// Gives <paramref name="definition"/> every field of <paramref name="wanted"/> that
    /// differs, and the extra data <paramref name="extraData"/> says beside its behaviour's
    /// section; a logic it comes to run brings what a pack or the server says that furni does. What
    /// a pack's behaviour gave it stays, unless the item names another logic. Its
    /// sprite id stays: the hotel gave it, and no item says one.
    /// The change for the history, of the fields that differed; null when none did.
    /// </summary>
    private static GamedataChangeEntity? Change(
        FurnitureDefinitionEntity definition,
        FurnitureDefinitionEntity wanted,
        JsonObject? extraData,
        FurnitureBehaviourSet behaviourSet
    )
    {
        var isWall = definition.ProductType == ProductType.Wall;
        var keys = FurnitureFields.All.Where(x => x.AppliesTo(isWall)).Select(x => x.Key).ToList();
        var label = definition.Name;
        var logic = definition.Logic;
        var before = FurnitureRecords.Fields(definition, keys);
        var behaviours =
            behaviourSet.IsOn(definition)
            && FurnitureBehaviours.MayTake(wanted.Logic, definition.Logic)
                ? FurnitureBehaviour.FieldsOf(definition.Logic)
                : [];

        foreach (
            var key in keys.Where(key =>
                key is not (FurnitureContentItems.EXTRA_DATA_KEY or FurnitureRecords.SPRITE_ID_KEY)
                && !behaviours.Contains(key)
            )
        )
            FurnitureFields.ByKey[key].Write(definition, FurnitureFields.ByKey[key].Read(wanted));

        // After the logic: the section that stays is the one the logic it now runs reads.
        var held = FurnitureContentItems.ExtraDataWith(definition, extraData);

        if (!FurnitureContentItems.SameExtraData(definition.ExtraData, held))
            definition.ExtraData = held;

        if (definition.Logic != logic)
            FurnitureBehaviourApplier.Apply(definition, behaviourSet);

        var after = FurnitureRecords.Fields(definition, keys);

        foreach (var key in keys.Where(key => FurnitureField.Same(before[key], after[key])))
        {
            before.Remove(key);
            after.Remove(key);
        }

        return after.Count == 0
            ? null
            : GamedataChangeSets.Change(
                GamedataRecordType.FurnitureDefinition,
                label,
                before.ToJsonString(),
                after.ToJsonString(),
                definition.Id
            );
    }

    /// <summary>The staff member behind a pack's install; nobody for the hotel's own retry.</summary>
    private static PlayerId? PlayerOf(ContentActor actor) =>
        actor.Player.Value > 0 ? actor.Player : null;
}
