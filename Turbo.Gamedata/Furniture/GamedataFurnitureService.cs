using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Assets;
using Turbo.Assets.Furniture;
using Turbo.Database.Context;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Extensions;
using Turbo.Database.Furniture;
using Turbo.Gamedata.Assets;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Effects;
using Turbo.Gamedata.Furniture.Behaviours;
using Turbo.Gamedata.Habbo;
using Turbo.Habbo.Libraries;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Providers;

namespace Turbo.Gamedata.Furniture;

/// <summary>
/// Habbo's furniture taken in, and definitions edited (<see cref="IGamedataFurnitureService"/>).
/// Definitions are matched to Habbo's items by kind and classname. Habbo's items the hotel no
/// longer has a match for are added; the hotel's definitions Habbo dropped are left alone. Every
/// write reloads the definition provider and has the files built again. A definition made for a
/// new item gets the logic the server registers under its classname, if there is one, and what
/// an installed pack or the server says that furni does (<see cref="FurnitureBehaviourLibrary"/>). Plugin
/// content that waited for a furni is given once a write has made it (<paramref name="retry"/>).
/// </summary>
internal sealed partial class GamedataFurnitureService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IOptions<GamedataConfig> config,
    IFurnitureDefinitionProvider definitions,
    IGamedataFileService files,
    FurnitureOfferCatalog offers,
    HabboReleaseItems habboItems,
    HabboFurnitureFiles furnitureFiles,
    FurnitureStatusIndex statuses,
    GamedataWriteLock writes,
    IRoomObjectLogicProvider logics,
    IAssetBundleStore bundles,
    FurnitureBehaviourLibrary behaviours,
    TimeProvider time,
    ILogger<GamedataFurnitureService> logger,
    IPackRetry? retry = null
) : IGamedataFurnitureService
{
    // specialtype, which with the sprite id tells the client's furniture apart.
    private const string SPECIAL_TYPE_KEY = "specialtype";

    // Colour variants are named name*N (chair*2).
    private const string COLOUR_VARIANT_MARK = "*";

    /// <summary>
    /// The fields a logic change may write: the logic, and what <see cref="FurnitureBehaviourApplier"/>
    /// gives the new one (a crackable's states and usage, a section of extra data).
    /// </summary>
    private static readonly string[] LOGIC_CHANGE_KEYS =
    [
        FurnitureRecords.LOGIC_KEY,
        "states",
        "usagepolicy",
        "canstandon",
        "extradata",
    ];

    private static readonly JsonSerializerOptions DRAFT_JSON = new(JsonSerializerDefaults.Web);

    private readonly GamedataConfig _config = config.Value;

    /// <summary>The classnames of the definitions writes have made that no retry was told of yet.</summary>
    private readonly ConcurrentQueue<string> _made = new();
    private readonly KeptUntilChanged<
        (FurnitureDataVersion, long, int?),
        FurnitureImportPreview?
    > _previews = new();

    public async Task<FurnitureImportPreview?> PreviewImportAsync(
        int? releaseId,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var version = await FurnitureDataVersion
            .ReadAsync(dbCtx, _config.HabboDomain, ct)
            .ConfigureAwait(false);

        return await _previews
            .GetAsync(
                (version, behaviours.Revision, releaseId),
                () => WorkOutPreviewAsync(dbCtx, releaseId, ct),
                ct
            )
            .ConfigureAwait(false);
    }

    private async Task<FurnitureImportPreview?> WorkOutPreviewAsync(
        TurboDbContext dbCtx,
        int? releaseId,
        CancellationToken ct
    )
    {
        var release = await dbCtx
            .HabboReleases.FindOrLatestAsync(releaseId, _config.HabboDomain, ct)
            .ConfigureAwait(false);

        if (release is null)
            return null;

        var files = await furnitureFiles.LoadAsync(ct).ConfigureAwait(false);
        var behaviourSet = await behaviours.GetAsync(ct).ConfigureAwait(false);
        var (_, planned) = await PlanAsync(
                dbCtx,
                release,
                files,
                [],
                behaviourSet,
                tracked: false,
                ct
            )
            .ConfigureAwait(false);

        // Of each item only what the preview says is kept: the parsed release would be 100 MB.
        var items = planned
            .Select(x =>
                (
                    File: HabboFurnitureFiles.FileOf(x.Habbo),
                    Change: x.Action is null ? null : x.ToSnapshot()
                )
            )
            .ToList();

        // The clashes first: they are what staff have something to decide about.
        var touched = items
            .Select(x => x.Change)
            .OfType<FurnitureImportItem>()
            .OrderBy(x => x.Action != FurnitureImportAction.Clash)
            .ToList();

        return new FurnitureImportPreview
        {
            Release = release.ToSnapshot(),
            Added = touched.Count(x => x.Action == FurnitureImportAction.Add),
            Updated = touched.Count(x => x.Action == FurnitureImportAction.Update),
            Kept = touched.Count(x => x.Action == FurnitureImportAction.Keep),
            Clashes = touched.Count(x => x.Action == FurnitureImportAction.Clash),
            Unchanged = items.Count - touched.Count,
            FilesToRead = HabboFurnitureFiles.Missing(items.Select(x => x.File), files).Count,
            Items = [.. touched.Take(_config.PreviewItemLimit)],
            Truncated = touched.Count > _config.PreviewItemLimit,
        };
    }

    public async Task<GamedataChangeSetSnapshot?> ImportAsync(
        int releaseId,
        IReadOnlyCollection<int> takeAsHabbo,
        PlayerId? player,
        CancellationToken ct
    )
    {
        return await InTurnAsync(() => ImportLockedAsync(releaseId, takeAsHabbo, player, ct), ct)
            .ConfigureAwait(false);
    }

    private async Task<GamedataChangeSetSnapshot?> ImportLockedAsync(
        int releaseId,
        IReadOnlyCollection<int> takeAsHabbo,
        PlayerId? player,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var release = await dbCtx
            .HabboReleases.FindOrLatestAsync(releaseId, _config.HabboDomain, ct)
            .ConfigureAwait(false);

        if (release is null)
            return null;

        var files = await furnitureFiles.LoadAsync(ct).ConfigureAwait(false);
        var behaviourSet = await behaviours.GetAsync(ct).ConfigureAwait(false);
        var (hotels, planned) = await PlanAsync(
                dbCtx,
                release,
                files,
                takeAsHabbo,
                behaviourSet,
                tracked: true,
                ct
            )
            .ConfigureAwait(false);
        var plan = new ImportPlan(hotels, [.. planned]);
        var now = time.GetUtcNow().UtcDateTime;
        var changes = new List<(GamedataChangeEntity Change, ImportedRow Row)>();
        var added = 0;
        var updated = 0;

        var tx = await dbCtx.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        await using var txScope = tx.ConfigureAwait(false);

        foreach (var item in plan.Items)
        {
            // Nothing of a clash is written, not even Habbo's record of it: with that record the
            // next release would merge into a furni nobody said was Habbo's.
            if (item.Action == FurnitureImportAction.Clash)
                continue;

            if (item.Action == FurnitureImportAction.Add)
            {
                var definition = FurnitureRecords.Create(
                    item.ProductType,
                    plan.Numbers.TakeHabbos(item.ProductType, item.SpriteId),
                    item.ClassName,
                    item.Logic!,
                    item.Habbo
                );

                // What its logic needs that Habbo's furni data does not say: a fridge's drinks,
                // a crackable's contents. Habbo's fields were written first, so a state count
                // or usage the behaviour knows better replaces them.
                FurnitureBehaviourApplier.Apply(definition, behaviourSet);

                dbCtx.FurnitureDefinitions.Add(definition);
                changes.Add(
                    (Change(item.ClassName, GamedataRecordType.FurnitureDefinition), definition)
                );
                added++;
            }
            else if (item.Action == FurnitureImportAction.Update)
            {
                var definition = item.Definition!;
                var keys = item.Fields.Where(x => !x.Kept).Select(x => x.Field).ToList();
                var before = FurnitureRecords.Fields(definition, keys);

                foreach (var key in keys)
                    FurnitureFields.ByKey[key].Write(definition, item.Habbo[key]);

                var change = Change(item.ClassName, GamedataRecordType.FurnitureDefinition);

                change.RecordId = definition.Id;
                change.Before = before.ToJsonString();
                change.After = FurnitureRecords.Fields(definition, keys).ToJsonString();
                changes.Add((change, definition));
                updated++;
            }

            var data = item.Habbo.ToJsonString();

            if (item.Base is { } known)
            {
                if (known.Data == data && known.SpriteId == item.SpriteId)
                    continue;

                var change = Change(item.ClassName, GamedataRecordType.HabboFurniture);

                change.RecordId = known.Id;
                change.Before = known.Data;
                change.After = data;
                changes.Add((change, known));

                known.Data = data;
                known.SpriteId = item.SpriteId;
                known.HabboReleaseEntityId = release.Id;
            }
            else
            {
                var row = new HabboFurnitureEntity
                {
                    ProductType = item.ProductType,
                    ClassName = item.ClassName,
                    SpriteId = item.SpriteId,
                    Data = data,
                    HabboReleaseEntityId = release.Id,
                };

                var change = Change(item.ClassName, GamedataRecordType.HabboFurniture);

                change.After = data;
                dbCtx.HabboFurniture.Add(row);
                changes.Add((change, row));
            }
        }

        release.ImportedAt = now;

        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        var clashes = plan.Count(FurnitureImportAction.Clash);
        GamedataChangeSetEntity? changeSet = null;

        if (changes.Count > 0)
        {
            changeSet = GamedataChangeSets.Create(
                GamedataChangeKind.Import,
                $"Habbo {release.Revision}: {added} added, {updated} updated, {plan.Count(FurnitureImportAction.Keep)} kept as the hotel has them{(clashes > 0 ? $", {clashes} left out as clashes" : string.Empty)}",
                player,
                []
            );
            changeSet.HabboReleaseEntityId = release.Id;

            foreach (var (change, row) in changes)
            {
                // Rows made by this import have their ids only now that they are saved.
                change.RecordId = row switch
                {
                    FurnitureDefinitionEntity definition => definition.Id,
                    HabboFurnitureEntity habbo => habbo.Id,
                };

                if (change.Before is null && row is FurnitureDefinitionEntity made)
                    change.After = FurnitureRecords.Created(made).ToJsonString();

                changeSet.Changes!.Add(change);
            }

            dbCtx.GamedataChangeSets.Add(changeSet);

            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        await tx.CommitAsync(ct).ConfigureAwait(false);

        logger.LogInformation(
            "Imported Habbo release {ReleaseId} ({Revision}): {Added} furniture added, {Updated} updated, {Kept} kept as the hotel has them, {Clashes} left out because the hotel has a furni of its own under the classname",
            release.Id,
            release.Revision,
            added,
            updated,
            plan.Count(FurnitureImportAction.Keep),
            clashes
        );

        foreach (var item in plan.Items.Where(x => x.Action == FurnitureImportAction.Add))
            _made.Enqueue(item.ClassName);

        await AfterWriteAsync(ct).ConfigureAwait(false);

        return changeSet?.ToSnapshot(changeSet.Changes!.Count);
    }

    public async Task<FurnitureListPage> ListAsync(
        string? query,
        ProductType? type,
        FurnitureTag? tag,
        int page,
        CancellationToken ct
    )
    {
        var pageSize = Math.Max(1, _config.FurniturePageSize);
        var searched = await SearchAsync(query, type, ct).ConfigureAwait(false);
        var found = Tagged(searched, tag);

        return new FurnitureListPage
        {
            Items = [.. found.Skip(Math.Max(0, page) * pageSize).Take(pageSize)],
            Total = found.Count,
            PageSize = pageSize,
            TagCounts = searched
                .SelectMany(x => x.Tags)
                .GroupBy(x => x)
                .ToImmutableDictionary(g => g.Key, g => g.Count()),
            Searched = searched.Count,
        };
    }

    public async Task<ImmutableArray<int>> ListIdsAsync(
        string? query,
        ProductType? type,
        FurnitureTag? tag,
        CancellationToken ct
    ) =>
        [
            .. Tagged(await SearchAsync(query, type, ct).ConfigureAwait(false), tag)
                .Select(x => x.Id),
        ];

    /// <summary>The definitions a search finds, before a tag narrows them.</summary>
    private async Task<List<FurnitureListItem>> SearchAsync(
        string? query,
        ProductType? type,
        CancellationToken ct
    )
    {
        var all = await statuses.GetAsync(ct).ConfigureAwait(false);
        var text = query?.Trim() ?? string.Empty;
        var number = int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? id
            : (int?)null;

        return all.Where(x =>
                (type is null || x.ProductType == type)
                && (
                    text.Length == 0
                    || x.Id == number
                    || x.SpriteId == number
                    || x.ClassName.Contains(text, StringComparison.OrdinalIgnoreCase)
                    || x.Name?.Contains(text, StringComparison.OrdinalIgnoreCase) == true
                )
            )
            .ToList();
    }

    private static List<FurnitureListItem> Tagged(
        List<FurnitureListItem> items,
        FurnitureTag? tag
    ) => tag is { } only ? items.Where(x => x.Tags.Contains(only)).ToList() : items;

    public async Task<FurnitureDefinitionDetail?> GetDefinitionAsync(int id, CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var definition = await dbCtx
            .FurnitureDefinitions.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, ct)
            .ConfigureAwait(false);

        return definition is null
            ? null
            : await DetailAsync(dbCtx, definition, ct).ConfigureAwait(false);
    }

    public async Task<FurnitureDefinitionDetail?> UpdateDefinitionAsync(
        int id,
        JsonObject fields,
        PlayerId player,
        CancellationToken ct
    )
    {
        return await InTurnAsync(() => UpdateDefinitionLockedAsync(id, fields, player, ct), ct)
            .ConfigureAwait(false);
    }

    private async Task<FurnitureDefinitionDetail?> UpdateDefinitionLockedAsync(
        int id,
        JsonObject fields,
        PlayerId player,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var definition = await dbCtx
            .FurnitureDefinitions.FirstOrDefaultAsync(x => x.Id == id, ct)
            .ConfigureAwait(false);

        if (definition is null)
            return null;

        var incoming = new Dictionary<string, JsonNode?>();

        // Every value is checked before any is written, so a bad one changes nothing.
        foreach (var (key, normalized) in Checked(fields, definition.ProductType))
            if (!FurnitureFields.ByKey[key].Holds(definition, normalized))
                incoming[key] = normalized;

        CheckLogicKind(incoming, definition.ProductType);
        await CheckIdentityAsync(dbCtx, definition, incoming, ct).ConfigureAwait(false);

        if (incoming.Count > 0)
        {
            var before = FurnitureRecords.Fields(definition, incoming.Keys);

            foreach (var (key, value) in incoming)
                FurnitureFields.ByKey[key].Write(definition, value);

            dbCtx.GamedataChangeSets.Add(
                GamedataChangeSets.Create(
                    GamedataChangeKind.Edit,
                    $"Edited {definition.Name}: {string.Join(", ", incoming.Keys)}",
                    player,
                    [
                        GamedataChangeSets.Change(
                            GamedataRecordType.FurnitureDefinition,
                            definition.Name,
                            before.ToJsonString(),
                            FurnitureRecords.Fields(definition, incoming.Keys).ToJsonString(),
                            definition.Id
                        ),
                    ]
                )
            );

            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

            logger.LogInformation(
                "Player {PlayerId} edited furniture definition {DefinitionId} ({ClassName}): {Fields}",
                player.Value,
                definition.Id,
                definition.Name,
                string.Join(", ", incoming.Keys)
            );

            // Renamed, it is the furni content may have waited for under its new name.
            if (incoming.ContainsKey(FurnitureRecords.CLASS_NAME_KEY))
                _made.Enqueue(definition.Name);

            await AfterWriteAsync(ct).ConfigureAwait(false);
        }

        return await DetailAsync(dbCtx, definition, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// The fields' values as a definition of the kind holds them. Throws
    /// <see cref="ArgumentException"/> for a key it can't hold or a value of the wrong kind.
    /// </summary>
    internal static Dictionary<string, JsonNode?> Checked(JsonObject fields, ProductType type)
    {
        var isWall = type == ProductType.Wall;
        var values = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);

        foreach (var (key, value) in fields)
        {
            if (!FurnitureFields.ByKey.TryGetValue(key, out var field) || !field.AppliesTo(isWall))
                throw new ArgumentException(
                    $"{key} is not a field a {(isWall ? "wall" : "floor")} item's definition holds.",
                    key
                );

            var normalized = field.Normalize(value);

            if (
                field.MaxLength is { } max
                && normalized?.GetValue<string>() is { Length: var length }
                && length > max
            )
                throw new ArgumentException($"{key} can be at most {max} characters.", key);

            if (field.Check(normalized) is { } problem)
                throw new ArgumentException(problem, key);

            values[key] = normalized;
        }

        return values;
    }

    /// <summary>
    /// Refuses a logic the server has for another kind of object, as a floor furni's on a wall
    /// item. One it has for nothing is kept: a plugin that is not loaded may bring it.
    /// </summary>
    private void CheckLogicKind(IReadOnlyDictionary<string, JsonNode?> values, ProductType type)
    {
        if (
            values.GetValueOrDefault(FurnitureRecords.LOGIC_KEY)?.GetValue<string>() is { } logic
            && LogicKindProblem(logic, type) is { } problem
        )
            throw new ArgumentException(problem, FurnitureRecords.LOGIC_KEY);
    }

    /// <summary>Why a definition of the kind can't run the logic; null when it can.</summary>
    private string? LogicKindProblem(string logic, ProductType type) =>
        logics.LogicTypes.Contains(logic, StringComparer.Ordinal)
        && !logics.LogicTypesFor(type).Contains(logic, StringComparer.Ordinal)
            ? $"{logic} is not a logic a {(type == ProductType.Wall ? "wall" : "floor")} item can run."
            : null;

    public async Task<FurnitureDraft?> DraftFromBundleAsync(string bundle, CancellationToken ct)
    {
        if (!bundles.IsValidName(bundle))
            return null;

        var path = bundles.FullPathOf(AssetBundleKind.Furniture, bundle);

        return File.Exists(path)
            ? await DraftFromFileAsync(
                    bundle,
                    await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false),
                    ct
                )
                .ConfigureAwait(false)
            : null;
    }

    public async Task<FurnitureDraft> DraftFromFileAsync(
        string bundle,
        byte[] data,
        CancellationToken ct
    )
    {
        FurnitureAssetInfo info;

        try
        {
            info = FurnitureAssetReader.Read(data, bundle);
        }
        catch (AssetFormatException ex)
        {
            throw new ArgumentException($"The bundle {bundle} can't be read: {ex.Message}", ex);
        }

        var type = FurnitureDrafts.TypeOf(info);
        var logic = FurnitureDrafts.LogicOf(
            type,
            bundle,
            info,
            logics.LogicTypesFor(type).ToHashSet(StringComparer.Ordinal),
            await behaviours.GetAsync(ct).ConfigureAwait(false)
        );
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var variants = bundle + COLOUR_VARIANT_MARK;
        var existing = await dbCtx
            .FurnitureDefinitions.AsNoTracking()
            .Where(x => x.Name == bundle || x.Name.StartsWith(variants))
            .OrderBy(x => x.Id)
            .Select(x => new FurnitureDraftDefinition
            {
                Id = x.Id,
                ProductType = x.ProductType,
                ClassName = x.Name,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return new FurnitureDraft
        {
            Bundle = bundle,
            ProductType = type,
            Fields = FurnitureDrafts.Fields(bundle, type, logic, info).ToJsonString(),
            File = JsonSerializer.Serialize(info, DRAFT_JSON),
            Colors = FurnitureDrafts.Colors(info),
            Existing = [.. existing],
        };
    }

    public Task<ImmutableArray<int>> CreateDefinitionsAsync(
        ProductType type,
        JsonObject fields,
        IReadOnlyCollection<int> colors,
        PlayerId player,
        CancellationToken ct
    ) => InTurnAsync(() => CreateDefinitionsLockedAsync(type, fields, colors, player, ct), ct);

    private async Task<ImmutableArray<int>> CreateDefinitionsLockedAsync(
        ProductType type,
        JsonObject fields,
        IReadOnlyCollection<int> colors,
        PlayerId player,
        CancellationToken ct
    )
    {
        if (type is not (ProductType.Floor or ProductType.Wall))
            throw new ArgumentException("A definition is of a floor or a wall item.", nameof(type));

        var values = Checked(fields, type);

        CheckLogicKind(values, type);

        if (
            !values.Remove(FurnitureRecords.CLASS_NAME_KEY, out var name)
            || name?.GetValue<string>() is not { Length: > 0 } className
        )
            throw new ArgumentException(
                "A definition needs a classname.",
                FurnitureRecords.CLASS_NAME_KEY
            );

        if (className.Contains(COLOUR_VARIANT_MARK, StringComparison.Ordinal))
            throw new ArgumentException(
                $"The classname is the plain item's: its colours are made as {className}{COLOUR_VARIANT_MARK}N.",
                FurnitureRecords.CLASS_NAME_KEY
            );

        if (colors.Any(x => x <= 0))
            throw new ArgumentException("A colour is a number above 0.", nameof(colors));

        values.Remove(FurnitureRecords.SPRITE_ID_KEY, out var givenId);
        values.Remove(FurnitureRecords.LOGIC_KEY, out var givenLogic);

        var registered = logics.LogicTypesFor(type).ToHashSet(StringComparer.Ordinal);
        var behaviourSet = await behaviours.GetAsync(ct).ConfigureAwait(false);
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var numbers = await FurnitureNumbers.LoadAsync(dbCtx, ct).ConfigureAwait(false);
        var made = new List<FurnitureDefinitionEntity>();

        foreach (var color in colors.Distinct().Order().Prepend(0))
        {
            var variant = color == 0 ? className : $"{className}{COLOUR_VARIANT_MARK}{color}";
            var spriteId =
                color == 0 && givenId is not null
                    ? givenId.GetValue<int>()
                    : numbers.TakeNext(type);
            var definition = FurnitureRecords.Blank(
                type,
                spriteId,
                variant,
                givenLogic?.GetValue<string>() ?? DefaultFurnitureLogic.For(type)
            );

            foreach (var (key, value) in values)
                FurnitureFields.ByKey[key].Write(definition, value);

            // No logic given: the one the server knows it by, over the fields it was given.
            if (givenLogic is null)
                definition.Logic = FurnitureDrafts.LogicOf(
                    definition,
                    null,
                    registered,
                    behaviourSet
                );

            FurnitureBehaviourApplier.Apply(definition, behaviourSet);

            await CheckIdentityAsync(
                    dbCtx,
                    definition,
                    new Dictionary<string, JsonNode?>
                    {
                        [FurnitureRecords.CLASS_NAME_KEY] = variant,
                        [FurnitureRecords.SPRITE_ID_KEY] = spriteId,
                    },
                    ct
                )
                .ConfigureAwait(false);

            numbers.Take(type, spriteId);
            made.Add(definition);
        }

        dbCtx.FurnitureDefinitions.AddRange(made);
        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        dbCtx.GamedataChangeSets.Add(
            GamedataChangeSets.Create(
                GamedataChangeKind.Edit,
                made.Count == 1
                    ? $"Made {className}"
                    : $"Made {className} and {made.Count - 1} colours of it",
                player,
                [
                    .. made.Select(x =>
                        GamedataChangeSets.Change(
                            GamedataRecordType.FurnitureDefinition,
                            x.Name,
                            null,
                            FurnitureRecords.Created(x).ToJsonString(),
                            x.Id
                        )
                    ),
                ]
            )
        );

        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        logger.LogInformation(
            "Player {PlayerId} made furniture definitions {ClassNames}",
            player.Value,
            string.Join(", ", made.Select(x => $"{x.Name} ({x.Id})"))
        );

        foreach (var definition in made)
            _made.Enqueue(definition.Name);

        await AfterWriteAsync(ct).ConfigureAwait(false);

        return [.. made.Select(x => x.Id)];
    }

    /// <summary>
    /// Refuses a classname another definition of the kind has (an import would not know which is
    /// Habbo's), and a sprite id and special type another of the kind has (the client tells
    /// furniture apart by them; the table keeps them unique).
    /// </summary>
    private static async Task CheckIdentityAsync(
        TurboDbContext dbCtx,
        FurnitureDefinitionEntity definition,
        IReadOnlyDictionary<string, JsonNode?> incoming,
        CancellationToken ct
    )
    {
        var others = dbCtx
            .FurnitureDefinitions.AsNoTracking()
            .Where(x => x.Id != definition.Id && x.ProductType == definition.ProductType);

        if (incoming.TryGetValue(FurnitureRecords.CLASS_NAME_KEY, out var name))
        {
            var className = name!.GetValue<string>();

            if (await others.AnyAsync(x => x.Name == className, ct).ConfigureAwait(false))
                throw new ArgumentException(
                    $"Another {Kind(definition)} definition is called {className}.",
                    FurnitureRecords.CLASS_NAME_KEY
                );
        }

        if (
            incoming.ContainsKey(FurnitureRecords.SPRITE_ID_KEY)
            || incoming.ContainsKey(SPECIAL_TYPE_KEY)
        )
        {
            var spriteId = incoming.TryGetValue(FurnitureRecords.SPRITE_ID_KEY, out var id)
                ? id!.GetValue<int>()
                : definition.SpriteId;
            var category = incoming.TryGetValue(SPECIAL_TYPE_KEY, out var special)
                ? (FurnitureCategory)special!.GetValue<int>()
                : definition.FurniCategory;
            var taken = await others
                .Where(x => x.SpriteId == spriteId && x.FurniCategory == category)
                .Select(x => x.Name)
                .FirstOrDefaultAsync(ct)
                .ConfigureAwait(false);

            if (taken is not null)
                throw new ArgumentException(
                    $"{taken} has sprite id {spriteId} with that special type already.",
                    FurnitureRecords.SPRITE_ID_KEY
                );
        }
    }

    private static string Kind(FurnitureDefinitionEntity definition) =>
        definition.ProductType == ProductType.Wall ? "wall" : "floor";

    public async Task<HabboValuesPreview> PreviewHabboValuesAsync(
        IReadOnlyCollection<string> fields,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    )
    {
        var chosen = Resolve(fields);
        var habbo = await habboItems.GetLatestAsync(ct).ConfigureAwait(false);
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var files = await furnitureFiles.LoadAsync(ct).ConfigureAwait(false);
        var differences = await HabboDifferencesAsync(
                dbCtx,
                chosen,
                ids,
                habbo,
                files,
                tracked: false,
                ct
            )
            .ConfigureAwait(false);

        return new HabboValuesPreview
        {
            ByField = chosen.ToImmutableDictionary(
                x => x.Key,
                x => differences.Count(d => d.Keys.Contains(x.Key))
            ),
            Definitions = differences.Count,
            Release = habbo?.Release,
        };
    }

    public Task<GamedataChangeSetSnapshot?> TakeHabboValuesAsync(
        IReadOnlyCollection<string> fields,
        IReadOnlyCollection<int>? ids,
        PlayerId player,
        CancellationToken ct
    ) => InTurnAsync(() => TakeHabboValuesLockedAsync(fields, ids, player, ct), ct);

    private async Task<GamedataChangeSetSnapshot?> TakeHabboValuesLockedAsync(
        IReadOnlyCollection<string> fields,
        IReadOnlyCollection<int>? ids,
        PlayerId player,
        CancellationToken ct
    )
    {
        var chosen = Resolve(fields);
        var habbo = await habboItems.GetLatestAsync(ct).ConfigureAwait(false);
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var files = await furnitureFiles.LoadAsync(ct).ConfigureAwait(false);
        var differences = await HabboDifferencesAsync(
                dbCtx,
                chosen,
                ids,
                habbo,
                files,
                tracked: true,
                ct
            )
            .ConfigureAwait(false);

        if (differences.Count == 0)
            return null;

        List<GamedataChangeEntity> changes = [];
        var changeSet = GamedataChangeSets.Create(
            GamedataChangeKind.HabboValues,
            $"Habbo's {string.Join(", ", chosen.Select(x => x.Key))} ({habbo!.Release.Revision}) for {differences.Count} furniture",
            player,
            changes
        );

        foreach (var (definition, keys, item) in differences)
        {
            var before = FurnitureRecords.Fields(definition, keys);

            foreach (var key in keys)
                FurnitureFields.ByKey[key].Write(definition, item[key]);

            changes.Add(
                GamedataChangeSets.Change(
                    GamedataRecordType.FurnitureDefinition,
                    definition.Name,
                    before.ToJsonString(),
                    FurnitureRecords.Fields(definition, keys).ToJsonString(),
                    definition.Id
                )
            );
        }

        dbCtx.GamedataChangeSets.Add(changeSet);

        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        logger.LogInformation(
            "Player {PlayerId} put Habbo's {Fields} back on {Count} furniture definitions",
            player.Value,
            string.Join(", ", chosen.Select(x => x.Key)),
            differences.Count
        );

        await AfterWriteAsync(ct).ConfigureAwait(false);

        return changeSet.ToSnapshot(changes.Count);
    }

    public async Task<VendingRepairPreviewSnapshot> PreviewVendingRepairAsync(
        IReadOnlyCollection<int>? ids,
        int page,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);
        var behaviourSet = await behaviours.GetAsync(ct).ConfigureAwait(false);
        var names = behaviourSet.On(FurnitureBehaviours.VENDING_MACHINE).ToArray();
        var candidates = await Among(dbCtx.FurnitureDefinitions.AsNoTracking(), ids)
            .Where(x =>
                x.ProductType == ProductType.Floor
                && (
                    x.Logic == FurnitureBehaviours.VENDING_MACHINE
                    || x.Logic == DefaultFurnitureLogic.FLOOR
                    || x.Logic == "none"
                    || x.Logic == ""
                )
                && (names.Contains(x.Name) || x.Name.Contains("*"))
            )
            .OrderBy(x => x.Name)
            .ThenBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var registered = logics.LogicTypesFor(ProductType.Floor).ToHashSet(StringComparer.Ordinal);
        var items = candidates
            .Select(x => FurnitureVendingRepairPlanner.Plan(x, registered, behaviourSet))
            .OfType<VendingRepairItemSnapshot>()
            .ToList();
        var pageSize = Math.Clamp(_config.FurniturePageSize, 1, 100);
        page = Math.Clamp(page, 0, Math.Max(0, (items.Count - 1) / pageSize));
        return new VendingRepairPreviewSnapshot
        {
            Items = [.. items.Skip(page * pageSize).Take(pageSize)],
            Total = items.Count,
            Page = page,
            PageSize = pageSize,
        };
    }

    public Task<GamedataChangeSetSnapshot?> RepairVendingAsync(
        IReadOnlyCollection<VendingRepairSelectionSnapshot> items,
        PlayerId player,
        CancellationToken ct
    ) => InTurnAsync(() => RepairVendingLockedAsync(items, player, ct), ct);

    private async Task<GamedataChangeSetSnapshot?> RepairVendingLockedAsync(
        IReadOnlyCollection<VendingRepairSelectionSnapshot> items,
        PlayerId player,
        CancellationToken ct
    )
    {
        if (
            items.Count is < 1 or > 100
            || items.Any(x => x is null || x.Id <= 0 || string.IsNullOrWhiteSpace(x.Version))
            || items.Select(x => x.Id).Distinct().Count() != items.Count
        )
            throw new ArgumentException(
                "Select between 1 and 100 distinct definitions from a current preview.",
                nameof(items)
            );

        var behaviourSet = await behaviours.GetAsync(ct).ConfigureAwait(false);
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);
        // InnoDB serializable reads retain locks until commit, so another process cannot edit
        // a selected row between its version check and this transaction's update/history write.
        var tx = await dbCtx
            .Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            .ConfigureAwait(false);
        await using var txScope = tx.ConfigureAwait(false);
        var ids = items.Select(x => x.Id).Order().ToArray();
        var selected = await dbCtx
            .FurnitureDefinitions.Where(x => ids.Contains(x.Id))
            .OrderBy(x => x.Id)
            .ToDictionaryAsync(x => x.Id, ct)
            .ConfigureAwait(false);
        var registered = logics.LogicTypesFor(ProductType.Floor).ToHashSet(StringComparer.Ordinal);
        var plans = new List<(FurnitureDefinitionEntity Definition, JsonObject After)>();
        foreach (var item in items.OrderBy(x => x.Id))
        {
            var plan = selected.TryGetValue(item.Id, out var definition)
                ? FurnitureVendingRepairPlanner.Plan(definition, registered, behaviourSet)
                : null;
            if (
                plan?.After is null
                || !string.Equals(plan.Version, item.Version, StringComparison.Ordinal)
            )
                throw new VendingRepairConflictException(
                    "A selected definition changed or is no longer repairable. Refresh the preview; nothing was changed."
                );
            var after = JsonNode.Parse(plan.After)!.AsObject();
            if (item.UseDefaultUsagePolicy)
                after["usagepolicy"] = plan.DefaultUsagePolicy;
            plans.Add((definition!, after));
        }

        var changes = new List<GamedataChangeEntity>();
        foreach (var (definition, after) in plans)
        {
            var keys = FurnitureVendingRepairPlanner
                .FIELDS.Where(key => !FurnitureFields.ByKey[key].Holds(definition, after[key]))
                .ToArray();
            var before = FurnitureRecords.Fields(definition, keys);
            foreach (var key in keys)
                FurnitureFields.ByKey[key].Write(definition, after[key]);
            changes.Add(
                GamedataChangeSets.Change(
                    GamedataRecordType.FurnitureDefinition,
                    definition.Name,
                    before.ToJsonString(),
                    FurnitureRecords.Fields(definition, keys).ToJsonString(),
                    definition.Id
                )
            );
        }
        var changeSet = GamedataChangeSets.Create(
            GamedataChangeKind.Edit,
            $"Repaired vending configuration for {plans.Count} furniture",
            player,
            changes
        );
        dbCtx.GamedataChangeSets.Add(changeSet);
        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
        await tx.CommitAsync(ct).ConfigureAwait(false);
        logger.LogInformation(
            "Player {PlayerId} repaired {Count} vending definitions",
            player.Value,
            plans.Count
        );
        await AfterWriteAsync(ct).ConfigureAwait(false);
        return changeSet.ToSnapshot(changes.Count);
    }

    public Task<GamedataChangeSetSnapshot?> SetLogicAsync(
        IReadOnlyCollection<int>? ids,
        string? logic,
        PlayerId player,
        CancellationToken ct
    ) => InTurnAsync(() => SetLogicLockedAsync(ids, logic, player, ct), ct);

    private async Task<GamedataChangeSetSnapshot?> SetLogicLockedAsync(
        IReadOnlyCollection<int>? ids,
        string? logic,
        PlayerId player,
        CancellationToken ct
    )
    {
        if (ids is null && logic is not null)
            throw new ArgumentException("Choose the furniture to give that logic.", nameof(ids));

        if (logic is not null && !logics.LogicTypes.Contains(logic, StringComparer.Ordinal))
            throw new ArgumentException($"{logic} is not a logic the server has.", nameof(logic));

        var chosen = ids?.ToHashSet();
        var items = (await statuses.GetAsync(ct).ConfigureAwait(false))
            .Where(x =>
                chosen is null ? x.Tags.Contains(FurnitureTag.LogicMismatch) : chosen.Contains(x.Id)
            )
            .ToList();

        // One that can't run it refuses the lot, as any bad value does, so nothing half-changes.
        foreach (var type in items.Select(x => x.ProductType).Distinct())
            CheckLogicKind(
                new Dictionary<string, JsonNode?> { [FurnitureRecords.LOGIC_KEY] = logic },
                type
            );

        var wanted = items
            .Select(x => (x.Id, Logic: logic ?? x.MatchingLogic))
            .Where(x => x.Logic is not null && x.Logic.Length > 0)
            .ToDictionary(x => x.Id, x => x.Logic!);
        var behaviourSet = await behaviours.GetAsync(ct).ConfigureAwait(false);
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var definitions = (
            await dbCtx
                .FurnitureDefinitions.Where(x => wanted.Keys.Contains(x.Id))
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            .Where(x => x.Logic != wanted[x.Id])
            .OrderBy(x => x.Id)
            .ToList();

        if (definitions.Count == 0)
            return null;

        var field = FurnitureFields.ByKey[FurnitureRecords.LOGIC_KEY];
        List<GamedataChangeEntity> changes = [];
        var changeSet = GamedataChangeSets.Create(
            GamedataChangeKind.Edit,
            logic is null
                ? $"Matching logic for {definitions.Count} furniture"
                : $"Logic {logic} for {definitions.Count} furniture",
            player,
            changes
        );

        foreach (var definition in definitions)
        {
            var before = FurnitureRecords.Fields(definition, LOGIC_CHANGE_KEYS);

            field.Write(definition, field.Normalize(JsonValue.Create(wanted[definition.Id])));

            // What the new logic needs that a pack or the server says: a crackable's contents, a
            // vending furni's hand items. Each field it changed goes in the history with the logic.
            FurnitureBehaviourApplier.Apply(definition, behaviourSet);

            if (LogicChange(definition, before) is { } change)
                changes.Add(change);
        }

        dbCtx.GamedataChangeSets.Add(changeSet);

        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        logger.LogInformation(
            "Player {PlayerId} set the logic of {Count} furniture definitions: {Changes}",
            player.Value,
            definitions.Count,
            string.Join(", ", definitions.Select(x => $"{x.Name}={x.Logic}"))
        );

        await AfterWriteAsync(ct).ConfigureAwait(false);

        return changeSet.ToSnapshot(changes.Count);
    }

    /// <summary>The fields by their furnidata keys, each once; a key no definition holds is refused.</summary>
    private static List<FurnitureField> Resolve(IReadOnlyCollection<string> keys)
    {
        var fields = new List<FurnitureField>();

        foreach (var key in keys.Select(x => x.Trim()).Distinct())
            fields.Add(
                FurnitureFields.ByKey.TryGetValue(key, out var field) && !field.ServerOnly
                    ? field
                    : throw new ArgumentException(
                        $"{key} is not a field a furniture definition holds.",
                        nameof(keys)
                    )
            );

        if (fields.Count == 0)
            throw new ArgumentException("Choose at least one field.", nameof(keys));

        return fields;
    }

    /// <summary>The definitions with these ids; every one when null.</summary>
    private static IQueryable<FurnitureDefinitionEntity> Among(
        IQueryable<FurnitureDefinitionEntity> definitions,
        IReadOnlyCollection<int>? ids
    ) => ids is null ? definitions : definitions.Where(x => ids.Contains(x.Id));

    /// <summary>
    /// Each definition of furniture Habbo's newest release has (matched as an import matches it),
    /// among <paramref name="ids"/> when given, with the chosen fields where its value is not Habbo's.
    /// </summary>
    private static async Task<
        List<(FurnitureDefinitionEntity Definition, List<string> Keys, JsonObject Habbo)>
    > HabboDifferencesAsync(
        TurboDbContext dbCtx,
        List<FurnitureField> fields,
        IReadOnlyCollection<int>? ids,
        HabboReleaseItems.Loaded? habbo,
        IReadOnlyDictionary<(string Asset, int Revision), HabboFurnitureAssetEntity> files,
        bool tracked,
        CancellationToken ct
    )
    {
        var differences = new List<(FurnitureDefinitionEntity, List<string>, JsonObject)>();

        if (habbo is null)
            return differences;

        var definitionQuery = Among(dbCtx.FurnitureDefinitions, ids)
            .Where(x => x.ProductType == ProductType.Floor || x.ProductType == ProductType.Wall);

        if (!tracked)
            definitionQuery = definitionQuery.AsNoTracking();

        var definitions = (await definitionQuery.ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(x => (x.ProductType, x.Name))
            .Select(g => g.MinBy(x => x.Id)!);

        foreach (var definition in definitions)
        {
            if (habbo.Items.Find(definition.ProductType, definition.Name) is not { } raw)
                continue;

            var item = HabboFurnitureFiles.Enrich(raw, files);
            var keys = FurnitureMerge
                .Differing(definition, item)
                .Where(fields.Contains)
                .Select(field => field.Key)
                .ToList();

            if (keys.Count > 0)
                differences.Add((definition, keys, item));
        }

        return differences;
    }

    private async Task<FurnitureDefinitionDetail> DetailAsync(
        TurboDbContext dbCtx,
        FurnitureDefinitionEntity definition,
        CancellationToken ct
    )
    {
        var stamps = await offers.GetAsync(ct).ConfigureAwait(false);
        var latest = await habboItems.GetLatestAsync(ct).ConfigureAwait(false);
        var habbo = latest?.Items.Find(definition.ProductType, definition.Name);
        var file = habbo is null
            ? null
            : await dbCtx
                .HabboFurnitureAssets.AsNoTracking()
                .FirstOrDefaultAsync(
                    x =>
                        x.AssetName == HabboFurnitureFiles.AssetName(definition.Name)
                        && x.Revision == HabboFurnitureFiles.Revision(habbo),
                    ct
                )
                .ConfigureAwait(false);

        if (habbo is not null && file is { Error: null })
            habbo = HabboFurnitureFiles.Enrich(
                habbo,
                new Dictionary<(string, int), HabboFurnitureAssetEntity>
                {
                    [(file.AssetName, file.Revision)] = file,
                }
            );

        var listed = (await statuses.GetAsync(ct).ConfigureAwait(false)).FirstOrDefault(x =>
            x.Id == definition.Id
        );

        return new FurnitureDefinitionDetail
        {
            Id = definition.Id,
            ProductType = definition.ProductType,
            ClassName = definition.Name,
            Item = FurnitureDataWriter.Item(definition, stamps.Offers, stamps.BuildersClubOffers),
            Habbo = habbo?.ToJsonString(),
            HabboFile = file?.Error ?? file?.Info,
            HabboFileRead = file is { Error: null },
            States = definition.TotalStates,
            Directions = [.. definition.Directions ?? []],
            AssetName = FurnitureAssetNames.BundleNameOf(definition.Name),
            ServerFields = FurnitureRecords
                .Fields(definition, FurnitureFields.All.Where(x => x.ServerOnly).Select(x => x.Key))
                .ToJsonString(),
            Tags = listed?.Tags ?? [],
            MatchingLogic = listed?.MatchingLogic,
            Posters = listed?.Posters,
        };
    }

    /// <summary>
    /// What became of the fields a logic change may write, for the history: only those that
    /// differ from <paramref name="before"/>; null when none does.
    /// </summary>
    private static GamedataChangeEntity? LogicChange(
        FurnitureDefinitionEntity definition,
        JsonObject before
    )
    {
        var after = FurnitureRecords.Fields(definition, LOGIC_CHANGE_KEYS);

        foreach (
            var key in LOGIC_CHANGE_KEYS.Where(key => FurnitureField.Same(before[key], after[key]))
        )
        {
            before.Remove(key);
            after.Remove(key);
        }

        return after.Count == 0
            ? null
            : GamedataChangeSets.Change(
                GamedataRecordType.FurnitureDefinition,
                definition.Name,
                before.ToJsonString(),
                after.ToJsonString(),
                definition.Id
            );
    }

    /// <summary>
    /// A write in its turn among the gamedata's writes. Once it is done and the turn given up,
    /// pack content that waited for a furni it made is given: that is a furniture write of its
    /// own, so it could not run inside this one.
    /// </summary>
    private async Task<T> InTurnAsync<T>(Func<Task<T>> write, CancellationToken ct)
    {
        var result = await writes.RunAsync(write, ct).ConfigureAwait(false);

        if (retry is null || _made.IsEmpty)
            return result;

        var arrived = new List<string>();

        while (_made.TryDequeue(out var className))
            arrived.Add(ContentNames.Furni(className));

        await retry.ArrivedAsync(arrived, ct).ConfigureAwait(false);

        return result;
    }

    /// <summary>Rooms and the files see the definitions as they now are.</summary>
    private async Task AfterWriteAsync(CancellationToken ct)
    {
        files.Invalidate(GamedataFiles.FURNITURE_DATA);

        try
        {
            await definitions.ReloadAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // The rows are written; rooms pick them up on the next reload.
            logger.LogError(ex, "Reloading furniture definitions after a gamedata change failed");
        }
    }

    /// <summary>
    /// The hotel's definitions, and every item of the release matched to the definition of it and
    /// to Habbo's last version of it. An item is parsed and matched as it is reached, each time, in
    /// the hotel's numbers (<see cref="HabboItemNumbers"/>): compared, written and kept in them.
    /// <para>
    /// A definition Habbo's records do not know, on a hotel that has taken a release in before, is
    /// a furni of the hotel's own that Habbo now has a classname in common with: a clash, of which
    /// nothing is written, unless it is the same as Habbo's in every field or staff say it is
    /// Habbo's (<paramref name="takeAsHabbo"/>, by definition id). Then it is merged as on a first
    /// import, and from then on it is Habbo's.
    /// </para>
    /// </summary>
    private async Task<(
        List<FurnitureDefinitionEntity> Definitions,
        IEnumerable<PlannedItem> Items
    )> PlanAsync(
        TurboDbContext dbCtx,
        HabboReleaseEntity release,
        IReadOnlyDictionary<(string Asset, int Revision), HabboFurnitureAssetEntity> files,
        IReadOnlyCollection<int> takeAsHabbo,
        FurnitureBehaviourSet behaviourSet,
        bool tracked,
        CancellationToken ct
    )
    {
        var definitionQuery = dbCtx.FurnitureDefinitions.Where(x =>
            x.ProductType == ProductType.Floor || x.ProductType == ProductType.Wall
        );
        var habboQuery = dbCtx.HabboFurniture.AsQueryable();

        if (!tracked)
        {
            definitionQuery = definitionQuery.AsNoTracking();
            habboQuery = habboQuery.AsNoTracking();
        }

        var allDefinitions = await definitionQuery.ToListAsync(ct).ConfigureAwait(false);
        var bases = (await habboQuery.ToListAsync(ct).ConfigureAwait(false)).ToDictionary(x =>
            (x.ProductType, x.ClassName)
        );

        // Should the hotel have two definitions of one classname, the oldest is Habbo's.
        var byName = allDefinitions
            .GroupBy(x => (x.ProductType, x.Name))
            .ToDictionary(g => g.Key, g => g.MinBy(x => x.Id)!);

        // Before the first release every definition came from somewhere else (another emulator's
        // tables), and all of Habbo's classnames among them are Habbo's furni.
        var hasHabboRecords = bases.Count > 0;
        var registered = new[] { ProductType.Floor, ProductType.Wall }.ToDictionary(
            type => type,
            type => logics.LogicTypesFor(type).ToHashSet(StringComparer.Ordinal)
        );
        var list = await habboItems.OfAsync(release, ct).ConfigureAwait(false);

        return (allDefinitions, list.Items.Select(x => Planned(x.Type, x.ClassName, x.Item)));

        PlannedItem Planned(ProductType type, string className, JsonObject item)
        {
            // With what its asset file said (its states), when the file was read.
            var habbo = HabboFurnitureFiles.Enrich(item, files);
            var spriteId = FurnitureValues.ToInt(habbo["id"], "id");

            byName.TryGetValue((type, className), out var definition);
            bases.TryGetValue((type, className), out var known);

            // Habbo's last version is read only for an item whose fields differ.
            var fields = definition is null
                ? []
                : FurnitureMerge.CompareLazily(
                    definition,
                    habbo,
                    new Lazy<JsonObject?>(
                        () => known is null ? null : JsonNode.Parse(known.Data) as JsonObject,
                        LazyThreadSafetyMode.None
                    )
                );
            var clash =
                definition is not null
                && known is null
                && hasHabboRecords
                && fields.Length > 0
                && !takeAsHabbo.Contains(definition.Id);
            FurnitureImportAction? action =
                definition is null ? FurnitureImportAction.Add
                : clash ? FurnitureImportAction.Clash
                : fields.Any(x => !x.Kept) ? FurnitureImportAction.Update
                : fields.Length > 0 ? FurnitureImportAction.Keep
                : null;

            return new PlannedItem(
                type,
                className,
                spriteId,
                habbo,
                definition,
                known,
                fields,
                action,
                // Only a definition being made gets a logic: an existing one keeps the
                // logic staff gave it. It is decided over Habbo's fields, as it will be made.
                definition is null
                    ? FurnitureDrafts.LogicOf(
                        FurnitureRecords.Create(
                            type,
                            spriteId,
                            className,
                            DefaultFurnitureLogic.For(type),
                            habbo
                        ),
                        HabboFurnitureFiles.ClientLogicOf(habbo, files),
                        registered[type],
                        behaviourSet
                    )
                    : null
            );
        }
    }

    private static GamedataChangeEntity Change(string className, GamedataRecordType type) =>
        GamedataChangeSets.Change(type, className, null, null);

    private sealed record PlannedItem(
        ProductType ProductType,
        string ClassName,
        int SpriteId,
        JsonObject Habbo,
        FurnitureDefinitionEntity? Definition,
        HabboFurnitureEntity? Base,
        ImmutableArray<FurnitureFieldChange> Fields,
        FurnitureImportAction? Action,
        string? Logic
    )
    {
        public FurnitureImportItem ToSnapshot() =>
            new()
            {
                ProductType = ProductType,
                ClassName = ClassName,
                SpriteId = SpriteId,
                DefinitionId = Definition?.Id,
                Action = Action!.Value,
                Fields = Fields,
                Logic = Logic,
            };
    }

    /// <summary>The row an import change is about, which has its id only once it is saved.</summary>
    private union ImportedRow(FurnitureDefinitionEntity, HabboFurnitureEntity);

    private sealed class ImportPlan(
        IReadOnlyCollection<FurnitureDefinitionEntity> definitions,
        IReadOnlyList<PlannedItem> items
    )
    {
        /// <summary>
        /// The sprite ids in use: a new item gets Habbo's, unless a definition of the hotel's
        /// own holds it.
        /// </summary>
        public FurnitureNumbers Numbers { get; } = NumbersOf(definitions, items);

        public IReadOnlyList<PlannedItem> Items => items;

        public int Count(FurnitureImportAction action) => items.Count(x => x.Action == action);

        private static FurnitureNumbers NumbersOf(
            IReadOnlyCollection<FurnitureDefinitionEntity> definitions,
            IReadOnlyList<PlannedItem> items
        )
        {
            var numbers = new FurnitureNumbers();

            foreach (var definition in definitions)
                numbers.Take(definition.ProductType, definition.SpriteId);

            foreach (var item in items)
                numbers.PassOver(item.ProductType, item.SpriteId);

            return numbers;
        }
    }
}
