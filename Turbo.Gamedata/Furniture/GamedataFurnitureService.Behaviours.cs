using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Context;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Furniture;
using Turbo.Gamedata.Furniture.Behaviours;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Packs;

namespace Turbo.Gamedata.Furniture;

/// <summary>
/// What the furniture behaviours section (<see cref="FurnitureBehaviourContentSection"/>) reads
/// and writes: the behaviour each floor definition holds, and a batch of them given or taken
/// back as one change set in the furniture's history, as an edit staff make is.
/// </summary>
internal sealed partial class GamedataFurnitureService
{
    private const string GONE = "The furni it was is gone.";

    /// <summary>
    /// The floor definitions that hold a behaviour, each with its id: those called one of
    /// <paramref name="names"/> or numbered one of <paramref name="ids"/>, and every one when
    /// both are null.
    /// </summary>
    internal async Task<List<(int Id, FurnitureBehaviour Behaviour)>> HeldBehavioursAsync(
        IReadOnlyCollection<string>? names,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var query = dbCtx
            .FurnitureDefinitions.AsNoTracking()
            .Where(x =>
                x.ProductType == ProductType.Floor
                && (
                    x.Logic == FurnitureBehaviours.CRACKABLE
                    || x.Logic == FurnitureBehaviours.VENDING_MACHINE
                    || x.Logic == FurnitureBehaviours.CRAFTING
                )
            );

        if (names is not null || ids is not null)
        {
            var called = names ?? [];
            var numbered = ids ?? [];

            query = query.Where(x => called.Contains(x.Name) || numbered.Contains(x.Id));
        }

        return
        [
            .. (await query.OrderBy(x => x.Id).ToListAsync(ct).ConfigureAwait(false))
                .Select(x => (x.Id, Behaviour: FurnitureBehaviour.Held(x, logger)))
                .Where(x => x.Behaviour is not null)
                .Select(x => (x.Id, x.Behaviour!)),
        ];
    }

    /// <summary>What furni do, by the installed packs and the server (<see cref="FurnitureBehaviourLibrary"/>).</summary>
    internal Task<FurnitureBehaviourSet> BehavioursAsync(CancellationToken ct) =>
        behaviours.GetAsync(ct);

    /// <summary>Those of <paramref name="names"/> the hotel has no floor definition called.</summary>
    internal async Task<HashSet<string>> MissingFloorAsync(
        IReadOnlyCollection<string> names,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var missing = names.ToHashSet(StringComparer.Ordinal);

        missing.ExceptWith(
            await dbCtx
                .FurnitureDefinitions.AsNoTracking()
                .Where(x => x.ProductType == ProductType.Floor && names.Contains(x.Name))
                .Select(x => x.Name)
                .ToListAsync(ct)
                .ConfigureAwait(false)
        );

        return missing;
    }

    /// <summary>
    /// Gives each definition its behaviour whole: the logic, the section in place of the one it
    /// holds, and the usage and states the behaviour says. An item without an id is for the
    /// floor definition called as its behaviour's furni is. Each answers the definition it is
    /// on, or why not, in <paramref name="items"/>' order: the hotel has no such furni, the
    /// server has no such logic, or the definition runs a logic staff chose for it. On a dry
    /// run nothing is written.
    /// </summary>
    internal Task<ImmutableArray<ContentWritten>> GiveBehavioursAsync(
        IReadOnlyList<(string Key, int? Id, FurnitureBehaviour Behaviour)> items,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => InTurnAsync(() => GiveBehavioursLockedAsync(items, actor, dryRun, ct), ct);

    private async Task<ImmutableArray<ContentWritten>> GiveBehavioursLockedAsync(
        IReadOnlyList<(string Key, int? Id, FurnitureBehaviour Behaviour)> items,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var names = items.Where(x => x.Id is null).Select(x => x.Behaviour.Furni).ToArray();
        var ids = items.Select(x => x.Id).OfType<int>().ToArray();
        var found = await dbCtx
            .FurnitureDefinitions.Where(x =>
                x.ProductType == ProductType.Floor && (names.Contains(x.Name) || ids.Contains(x.Id))
            )
            .OrderBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var byId = found.ToDictionary(x => x.Id);
        var byName = new Dictionary<string, FurnitureDefinitionEntity>(StringComparer.Ordinal);

        foreach (var definition in found)
            byName.TryAdd(definition.Name, definition);

        var registered = logics.LogicTypesFor(ProductType.Floor).ToHashSet(StringComparer.Ordinal);
        var answers = ImmutableArray.CreateBuilder<ContentWritten>(items.Count);
        List<GamedataChangeEntity> changes = [];

        foreach (var (key, id, behaviour) in items)
        {
            var definition = id is { } numbered
                ? byId.GetValueOrDefault(numbered)
                : byName.GetValueOrDefault(behaviour.Furni);

            if (definition is null)
            {
                answers.Add(
                    ContentWritten.Refused(
                        key,
                        id is null
                            ? $"The hotel has no floor furni called {behaviour.Furni}."
                            : GONE
                    )
                );
                continue;
            }

            if (!registered.Contains(behaviour.Logic))
            {
                answers.Add(
                    ContentWritten.Refused(
                        key,
                        $"This server has no logic called {behaviour.Logic}."
                    )
                );
                continue;
            }

            if (!FurnitureBehaviours.MayTake(definition.Logic, behaviour.Logic))
            {
                answers.Add(
                    ContentWritten.Refused(
                        key,
                        $"{definition.Name} runs the logic {definition.Logic}. Give it the logic {behaviour.Logic} on the Furniture page for it to take this."
                    )
                );
                continue;
            }

            var before = FurnitureRecords.Fields(definition, LOGIC_CHANGE_KEYS);

            FurnitureBehaviourApplier.Give(definition, behaviour, replace: true);

            if (LogicChange(definition, before) is { } change)
                changes.Add(change);

            answers.Add(ContentWritten.Done(key, TargetOf(definition.Id)));
        }

        await SaveBehavioursAsync(
                dbCtx,
                $"Behaviours of {changes.Count} furniture from the pack {actor.PackKey}",
                changes,
                actor,
                dryRun,
                ct
            )
            .ConfigureAwait(false);

        return answers.MoveToImmutable();
    }

    /// <summary>The changes as one set of the furniture's history, by the staff member behind the pack's install.</summary>
    private async Task SaveBehavioursAsync(
        TurboDbContext dbCtx,
        string summary,
        List<GamedataChangeEntity> changes,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        if (dryRun || changes.Count == 0)
            return;

        dbCtx.GamedataChangeSets.Add(
            GamedataChangeSets.Create(GamedataChangeKind.Edit, summary, PlayerOf(actor), changes)
        );

        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        logger.LogInformation("{Summary} (player {PlayerId})", summary, actor.Player.Value);

        await AfterWriteAsync(ct).ConfigureAwait(false);
    }

    private static string TargetOf(int id) => id.ToString(CultureInfo.InvariantCulture);
}
