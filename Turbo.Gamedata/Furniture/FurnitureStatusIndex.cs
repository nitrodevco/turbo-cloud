using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Database.Context;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata.Assets;
using Turbo.Gamedata.Furniture.Behaviours;
using Turbo.Gamedata.Habbo;
using Turbo.Habbo.Libraries;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Rooms.Providers;

namespace Turbo.Gamedata.Furniture;

/// <summary>
/// Every floor and wall definition with its tags (<see cref="FurnitureTag"/>): matched to Habbo's
/// newest release as an import matches it (kind and classname, with what its asset file said),
/// to the bundle of its asset, and to the catalogs players see.
/// <para>
/// Working it out reads every definition and every item Habbo's release has, one at a time, so it
/// is kept and worked out again only once something it is made from has changed: a definition
/// (every change the gamedata makes is a change set; others add or remove rows), a bundle, an
/// asset file read, Habbo's release, a catalog published, the logics the server registers, or the
/// behaviours the installed packs have (<see cref="FurnitureBehaviourLibrary"/>).
/// </para>
/// </summary>
internal sealed class FurnitureStatusIndex(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    HabboReleaseItems habboItems,
    HabboFurnitureFiles furnitureFiles,
    FurnitureOfferCatalog offers,
    IRoomObjectLogicProvider logics,
    FurnitureBehaviourLibrary behaviours,
    ILogger<FurnitureStatusIndex>? logger = null
)
{
    private readonly KeptUntilChanged<Key, List<FurnitureListItem>> _items = new();

    /// <summary>Every definition, by classname, with its tags.</summary>
    public async Task<IReadOnlyList<FurnitureListItem>> GetAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var stamps = await offers.GetAsync(ct).ConfigureAwait(false);
        var latest = await habboItems.GetLatestAsync(ct).ConfigureAwait(false);
        var known = await behaviours.GetAsync(ct).ConfigureAwait(false);
        var key = new Key(
            await RowsStamp.ReadAsync(dbCtx, dbCtx.FurnitureDefinitions, ct).ConfigureAwait(false),
            await BundlesStamp
                .ReadAsync(dbCtx.AssetBundles.Where(x => x.Kind == AssetBundleKind.Furniture), ct)
                .ConfigureAwait(false),
            await dbCtx.HabboFurnitureAssets.AsNoTracking().CountAsync(ct).ConfigureAwait(false),
            latest?.Release.Id,
            latest?.Numbers,
            stamps,
            logics.Version,
            behaviours.Revision
        );

        return await _items
            .GetAsync(key, () => BuildAsync(dbCtx, stamps, latest, known, ct), ct)
            .ConfigureAwait(false);
    }

    private async Task<List<FurnitureListItem>> BuildAsync(
        TurboDbContext dbCtx,
        FurnitureOfferCatalog.Stamps stamps,
        HabboReleaseItems.Loaded? latest,
        FurnitureBehaviourSet known,
        CancellationToken ct
    )
    {
        var definitions = await dbCtx
            .FurnitureDefinitions.AsNoTracking()
            .Where(x => x.ProductType == ProductType.Floor || x.ProductType == ProductType.Wall)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var files = await furnitureFiles.LoadAsync(ct).ConfigureAwait(false);

        // Most definitions hold what Habbo's item says: Habbo's last version of an item is read
        // only for one that does not, to tell Habbo's changes from the hotel's.
        var differing = definitions
            .Where(x =>
                HabboItemOf(latest, x, files) is { } item && FurnitureMerge.Differing(x, item).Any()
            )
            .Select(x => (x.ProductType, x.Name))
            .ToHashSet();
        var bases = await BasesAsync(dbCtx, differing, ct).ConfigureAwait(false);
        var bundles = (
            await dbCtx
                .AssetBundles.AsNoTracking()
                .Where(x => x.Kind == AssetBundleKind.Furniture)
                .Select(x => new Bundle(
                    x.Name,
                    x.Hash != null,
                    x.Error,
                    x.Source,
                    x.Revision,
                    x.Size
                ))
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToDictionary(x => x.Name, StringComparer.Ordinal);
        var habboRevisions = AssetRevisions(latest);
        var posters = bundles.Values.Count(x => x.HasFile && FurnitureAssetNames.IsPoster(x.Name));
        var registeredByType = definitions
            .Select(x => x.ProductType)
            .Distinct()
            .ToDictionary(x => x, x => logics.LogicTypesFor(x).ToHashSet(StringComparer.Ordinal));
        var clientLogics = ClientLogics(files);

        return
        [
            .. definitions
                .Select(definition =>
                {
                    var key = (definition.ProductType, definition.Name);
                    var changes = differing.Contains(key)
                        ? ChangesOf(
                            definition,
                            HabboItemOf(latest, definition, files)!,
                            bases.GetValueOrDefault(key)
                        )
                        : default;
                    var asset = FurnitureAssetNames.BundleNameOf(definition.Name);
                    int? drawnFromPosters = asset == FurnitureAssetNames.POSTER ? posters : null;
                    var bundle = bundles.GetValueOrDefault(asset) is { HasFile: true } kept
                        ? kept
                        : null;
                    var registered = registeredByType[definition.ProductType];
                    var matching = MatchingLogic(
                        definition,
                        clientLogics.GetValueOrDefault(
                            HabboFurnitureFiles.AssetName(definition.Name)
                        ),
                        registered,
                        known
                    );

                    return new FurnitureListItem
                    {
                        Id = definition.Id,
                        ProductType = definition.ProductType,
                        ClassName = definition.Name,
                        Name = definition.PublicName,
                        SpriteId = definition.SpriteId,
                        FurniLine = definition.FurniLine,
                        Category = definition.ClientCategory,
                        AssetName = asset,
                        BundleRevision = bundle?.Revision,
                        BundleSize = bundle?.Size,
                        BundleSource = bundle?.Source,
                        Logic = definition.Logic,
                        MatchingLogic = matching,
                        Posters = drawnFromPosters,
                        Tags = TagsOf(
                            latest?.Items.Contains(definition.ProductType, definition.Name) == true,
                            changes,
                            bundles.GetValueOrDefault(asset),
                            habboRevisions.TryGetValue(asset, out var revision) ? revision : null,
                            drawnFromPosters > 0,
                            stamps.Sold.Contains(definition.Id),
                            IsMismatch(definition.Logic, matching, registered),
                            IsVendingConfigurationMissing(definition),
                            logics.NeedsCustomParams(definition.Logic)
                                && string.IsNullOrWhiteSpace(definition.CustomParams)
                        ),
                    };
                })
                .OrderBy(x => x.ClassName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Id),
        ];
    }

    /// <summary>The release's item of a definition, with what its asset file said; null when Habbo has none.</summary>
    private static JsonObject? HabboItemOf(
        HabboReleaseItems.Loaded? latest,
        FurnitureDefinitionEntity definition,
        IReadOnlyDictionary<(string Asset, int Revision), HabboFurnitureAssetEntity> files
    ) =>
        latest?.Items.Find(definition.ProductType, definition.Name) is { } item
            ? HabboFurnitureFiles.Enrich(item, files)
            : null;

    /// <summary>
    /// Habbo's items of these kinds and classnames as they were last taken in, as JSON. The rows
    /// are passed over one at a time, so the others' data, most of the table, is never held.
    /// </summary>
    private static async Task<Dictionary<(ProductType, string), string>> BasesAsync(
        TurboDbContext dbCtx,
        IReadOnlySet<(ProductType, string)> wanted,
        CancellationToken ct
    )
    {
        var bases = new Dictionary<(ProductType, string), string>();

        if (wanted.Count == 0)
            return bases;

        var rows = dbCtx
            .HabboFurniture.AsNoTracking()
            .Select(x => new
            {
                x.ProductType,
                x.ClassName,
                x.Data,
            })
            .AsAsyncEnumerable();

        await foreach (var row in rows.WithCancellation(ct).ConfigureAwait(false))
        {
            if (wanted.Contains((row.ProductType, row.ClassName)))
                bases.TryAdd((row.ProductType, row.ClassName), row.Data);
        }

        return bases;
    }

    /// <summary>
    /// Of the fields where a definition's value is not Habbo's: whether an import would take any
    /// (Habbo's update), and whether any is the hotel's own.
    /// </summary>
    private static (bool Update, bool Edited) ChangesOf(
        FurnitureDefinitionEntity definition,
        JsonObject habbo,
        string? baseData
    )
    {
        var taken = FurnitureMerge
            .Compare(
                definition,
                habbo,
                baseData is null ? null : JsonNode.Parse(baseData) as JsonObject
            )
            .Where(x => !x.Kept)
            .Select(x => x.Field)
            .ToHashSet(StringComparer.Ordinal);

        return (
            taken.Count > 0,
            FurnitureMerge.Differing(definition, habbo).Any(x => !taken.Contains(x.Key))
        );
    }

    private static ImmutableArray<FurnitureTag> TagsOf(
        bool isHabbos,
        (bool Update, bool Edited) changes,
        Bundle? bundle,
        string? habboRevision,
        bool drawnFromPosters,
        bool sold,
        bool logicMismatch,
        bool vendingConfigurationMissing,
        bool customParamsMissing
    )
    {
        var tags = ImmutableArray.CreateBuilder<FurnitureTag>();

        if (!isHabbos)
            tags.Add(FurnitureTag.HotelOwn);

        if (changes.Update)
            tags.Add(FurnitureTag.HabboUpdate);

        if (changes.Edited)
            tags.Add(FurnitureTag.Edited);

        if (bundle is not { HasFile: true } && !drawnFromPosters)
            tags.Add(FurnitureTag.NoBundle);

        if (bundle?.Error is not null)
            tags.Add(FurnitureTag.BundleFailed);
        else if (
            bundle is { HasFile: true, Source: AssetBundleSource.Habbo }
            && habboRevision is not null
            && bundle.Revision != habboRevision
        )
            tags.Add(FurnitureTag.BundleOutdated);

        if (!sold)
            tags.Add(FurnitureTag.NotSold);

        if (logicMismatch)
            tags.Add(FurnitureTag.LogicMismatch);

        if (vendingConfigurationMissing)
            tags.Add(FurnitureTag.VendingConfigMissing);

        if (customParamsMissing)
            tags.Add(FurnitureTag.CustomParamsMissing);

        return tags.ToImmutable();
    }

    private bool IsVendingConfigurationMissing(FurnitureDefinitionEntity definition)
    {
        if (definition.ProductType != ProductType.Floor || definition.Logic != "vending_machine")
            return false;

        var data = FurnitureExtraDataSections.ReadDefinition<VendingMachineData>(
            definition.ExtraData,
            VendingMachineData.SECTION,
            logger ?? NullLogger<FurnitureStatusIndex>.Instance
        );
        return data is null || data.HandItems.IsDefaultOrEmpty || data.HandItems.Any(id => id <= 0);
    }

    /// <summary>
    /// The logic the server has for a definition as an import would give it
    /// (<see cref="FurnitureDrafts.LogicOf(FurnitureDefinitionEntity, string?, IReadOnlySet{string}, FurnitureBehaviourSet)"/>);
    /// null when that is the default.
    /// </summary>
    public static string? MatchingLogic(
        FurnitureDefinitionEntity definition,
        string? clientLogic,
        IReadOnlySet<string> registered,
        FurnitureBehaviourSet behaviours
    )
    {
        var logic = FurnitureDrafts.LogicOf(definition, clientLogic, registered, behaviours);

        return DefaultFurnitureLogic.IsDefault(logic) ? null : logic;
    }

    /// <summary>
    /// Whether a definition runs the default (or a logic the server does not have) where the
    /// server has one for it. A registered logic staff chose over the matching one is their call.
    /// </summary>
    public static bool IsMismatch(
        string logic,
        string? matching,
        IReadOnlySet<string> registered
    ) =>
        matching is not null
        && logic != matching
        && (DefaultFurnitureLogic.IsDefault(logic) || !registered.Contains(logic));

    /// <summary>The client logic each asset's newest read file names, by asset.</summary>
    private static Dictionary<string, string> ClientLogics(
        IReadOnlyDictionary<(string Asset, int Revision), HabboFurnitureAssetEntity> files
    ) =>
        files
            .Values.Where(x => x.Error is null && !string.IsNullOrEmpty(x.LogicType))
            .GroupBy(x => x.AssetName, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => g.MaxBy(x => x.Revision)!.LogicType!,
                StringComparer.Ordinal
            );

    /// <summary>
    /// The revision Habbo's newest release names for each asset: the highest of the classnames
    /// drawn from it, as a sync takes it (<see cref="HabboAssetLists"/>).
    /// </summary>
    private static Dictionary<string, string> AssetRevisions(HabboReleaseItems.Loaded? latest)
    {
        var revisions = new Dictionary<string, int>(StringComparer.Ordinal);

        if (latest is null)
            return [];

        foreach (var (className, revision) in latest.Items.Revisions)
        {
            var asset = FurnitureAssetNames.BundleNameOf(className);

            revisions[asset] = Math.Max(revisions.GetValueOrDefault(asset), revision);
        }

        return revisions.ToDictionary(
            x => x.Key,
            x => x.Value.ToString(CultureInfo.InvariantCulture),
            StringComparer.Ordinal
        );
    }

    private sealed record Bundle(
        string Name,
        bool HasFile,
        string? Error,
        AssetBundleSource Source,
        string? Revision,
        long Size
    );

    /// <summary>What the tags are made from, as cheaply as the database can say it.</summary>
    private sealed record Key(
        RowsStamp Definitions,
        BundlesStamp Bundles,
        int AssetFiles,
        int? Release,
        int? Numbers,
        FurnitureOfferCatalog.Stamps Stamps,
        int Logics,
        long Behaviours
    );
}
