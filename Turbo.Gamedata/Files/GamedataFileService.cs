using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Database.Context;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Extensions;
using Turbo.Gamedata.Assets;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Figures;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Guilds;
using Turbo.Gamedata.HotelView;
using Turbo.Gamedata.Plugins;
using Turbo.Gamedata.Products;
using Turbo.Gamedata.Texts;
using Turbo.Gamedata.Variables;
using Turbo.Habbo.Files;
using Turbo.Habbo.Libraries;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Settings;

namespace Turbo.Gamedata.Files;

/// <summary>
/// The gamedata files built from the database (<see cref="IGamedataFileService"/>): FurnitureData
/// from the definitions and the catalogs, the external texts from <c>gamedata_texts</c>, the
/// external variables from <c>gamedata_variables</c>, each that follows a server setting or another
/// file's address written with it and the reception's only while it is in use
/// (<see cref="HotelViewInUse"/>), and the figure and effect maps from the clothing and effect
/// bundles (<see cref="ClientMaps"/>), built again whenever one of those is kept, changed or removed.
/// Each file's current build is held in memory and built again when what it is made from
/// changes - a catalog snapshot replaced (a catalog published), another file's hash (for the
/// variables), its rows said to have changed (<see cref="Invalidate"/>), or the database saying they
/// changed (<see cref="RowsStamp"/>), asked at most every <see cref="GamedataConfig.FileCheckSeconds"/>
/// so an edit made on another silo reaches this one's files too. Each build is kept in <c>gamedata_builds</c> by its hash, the
/// newest <see cref="GamedataConfig.KeepBuilds"/> of a file besides the current one, so a client
/// that loaded an address before a rebuild still finds it. The same content always hashes the
/// same, so every silo names a build alike. The files made from a whole table are kept with what
/// they were made from (<see cref="BuildOrigin"/>), and a server started again takes the build that
/// is there while that is the same.
/// </summary>
internal sealed class GamedataFileService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IOptions<GamedataConfig> config,
    FurnitureOfferCatalog offers,
    IServerSettings settings,
    TimeProvider time,
    LoadedPluginGamedata plugins,
    ILogger<GamedataFileService> logger
) : IThemeFileService
{
    /// <summary>How much longer than the last a build of the furniture data may be and still fit the room made for it: an item is about 600 bytes.</summary>
    private const int FURNITURE_DATA_ROOM = 64 * 1024;

    private readonly GamedataConfig _config = config.Value;
    private readonly SemaphoreSlim _building = new(1, 1);
    private readonly ConcurrentDictionary<string, Build> _current = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, int> _versions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Stamped> _stamps = new(StringComparer.Ordinal);

    public async Task<GamedataFileContent> GetCurrentAsync(string file, CancellationToken ct)
    {
        RequireKnown(file);

        var inputs = await InputsAsync(file, ct).ConfigureAwait(false);
        var stamp = await StampAsync(file, ct).ConfigureAwait(false);

        if (
            _current.TryGetValue(file, out var current)
            && current.IsFor(VersionOf(file), inputs, stamp)
        )
            return current.Content;

        return await BuildAsync(file, force: false, ct).ConfigureAwait(false);
    }

    public async Task<GamedataFileContent?> GetAsync(string file, string hash, CancellationToken ct)
    {
        if (!GamedataFiles.IsKnown(file))
            return null;

        var current = await GetCurrentAsync(file, ct).ConfigureAwait(false);

        if (current.File.Hash == hash)
            return current;

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var kept = await dbCtx
            .GamedataBuilds.AsNoTracking()
            .FirstOrDefaultAsync(x => x.File == file && x.Hash == hash, ct)
            .ConfigureAwait(false);

        return kept is null ? null : new GamedataFileContent(kept.ToSnapshot(), kept.Content);
    }

    public Task<GamedataFileContent> RebuildAsync(string file, CancellationToken ct)
    {
        RequireKnown(file);

        return BuildAsync(file, force: true, ct);
    }

    public void Invalidate(string file)
    {
        _stamps.TryRemove(file, out _);
        _versions.AddOrUpdate(file, 1, (_, version) => version + 1);
        Invalidated?.Invoke(file);
    }

    /// <summary>
    /// Raised after a file's rows were said to have changed (<see cref="Invalidate"/>): live reload
    /// looks at whose look changed (<see cref="ThemeLiveReload"/>).
    /// </summary>
    public event Action<string>? Invalidated;

    private int VersionOf(string file) =>
        _versions.TryGetValue(file, out var version) ? version : 0;

    /// <summary>
    /// What a file is made from besides its rows: the catalogs, for FurnitureData; the other
    /// files' addresses and the settings' version, for the external variables. Worked out outside
    /// the build lock, as the addresses may build their files.
    /// </summary>
    private async Task<object?> InputsAsync(string file, CancellationToken ct) =>
        file switch
        {
            GamedataFiles.FURNITURE_DATA => await offers.GetAsync(ct).ConfigureAwait(false),
            GamedataFiles.EXTERNAL_VARIABLES => new ExternalVariablesFile.Inputs(
                await ExternalVariablesFile
                    .AddressesAsync(this, _config.PublicUrl, ct)
                    .ConfigureAwait(false),
                settings.Version
            ),
            GamedataFiles.FIGURE_MAP => await FigureMapStampAsync(ct).ConfigureAwait(false),
            GamedataFiles.EFFECT_MAP => await EffectMapStampAsync(ct).ConfigureAwait(false),
            _ => null,
        };

    /// <summary>What a map is built from: the bundles of the kind that have a file.</summary>
    private async Task<BundlesStamp> BundlesStampAsync(AssetBundleKind kind, CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return await BundlesStamp
            .ReadAsync(dbCtx.AssetBundles.Where(x => x.Kind == kind && x.Hash != null), ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// What the figure map is built from, cheaply: its bundles (<see cref="BundlesStampAsync"/>),
    /// and how many parts there are, drawn by a library and listed under one. A library that
    /// takes a part, or Habbo's map listing another, changes it without a bundle changing.
    /// </summary>
    private async Task<FigureMapStamp> FigureMapStampAsync(CancellationToken ct)
    {
        var bundles = await BundlesStampAsync(AssetBundleKind.Figure, ct).ConfigureAwait(false);
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var parts = dbCtx.FigureParts.AsNoTracking();

        return new FigureMapStamp(
            bundles,
            await parts.CountAsync(ct).ConfigureAwait(false),
            await parts.CountAsync(x => x.Library != null, ct).ConfigureAwait(false),
            await parts.CountAsync(x => x.Listed, ct).ConfigureAwait(false)
        );
    }

    private sealed record FigureMapStamp(BundlesStamp Bundles, int Parts, int Drawn, int Listed);

    /// <summary>
    /// What the effect map is built from, cheaply: its bundles (<see cref="BundlesStampAsync"/>),
    /// and how many effects there are and when one was last made. A library that becomes an
    /// effect changes it without a bundle changing.
    /// </summary>
    private async Task<EffectMapStamp> EffectMapStampAsync(CancellationToken ct)
    {
        var bundles = await BundlesStampAsync(AssetBundleKind.Effect, ct).ConfigureAwait(false);
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var effects = dbCtx.AvatarEffects.AsNoTracking();

        return new EffectMapStamp(
            bundles,
            await effects.CountAsync(ct).ConfigureAwait(false),
            await effects.MaxAsync(x => (DateTime?)x.CreatedAt, ct).ConfigureAwait(false)
        );
    }

    private sealed record EffectMapStamp(BundlesStamp Bundles, int Effects, DateTime? Latest);

    /// <summary>
    /// What the file's rows are, as the database says it (<see cref="ReadStampAsync"/>), kept for
    /// <see cref="GamedataConfig.FileCheckSeconds"/> so a request rarely asks. An edit on this silo
    /// forgets it (<see cref="Invalidate"/>); one on another is seen once it is asked again.
    /// </summary>
    private async Task<object?> StampAsync(string file, CancellationToken ct)
    {
        var now = time.GetUtcNow();

        if (
            _stamps.TryGetValue(file, out var known)
            && now - known.At < TimeSpan.FromSeconds(_config.FileCheckSeconds)
        )
            return known.Stamp;

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var stamp = await ReadStampAsync(dbCtx, file, now, ct).ConfigureAwait(false);

        _stamps[file] = new Stamped(stamp, now);

        return stamp;
    }

    /// <summary>
    /// What a file's rows are, as cheaply as the database can say it (<see cref="RowsStamp"/>).
    /// The badge parts are edited without a change set, and are few enough to read whole. The
    /// maps' bundles are read for every request already (<see cref="InputsAsync"/>).
    /// </summary>
    private static async Task<object?> ReadStampAsync(
        TurboDbContext dbCtx,
        string file,
        DateTimeOffset now,
        CancellationToken ct
    ) =>
        file switch
        {
            GamedataFiles.FURNITURE_DATA => await RowsStamp
                .ReadAsync(dbCtx, dbCtx.FurnitureDefinitions, ct)
                .ConfigureAwait(false),
            GamedataFiles.PRODUCT_DATA => await RowsStamp
                .ReadAsync(dbCtx, dbCtx.GamedataProducts, ct)
                .ConfigureAwait(false),
            GamedataFiles.FIGURE_DATA => await FigureRows
                .StampAsync(dbCtx, ct)
                .ConfigureAwait(false),
            GamedataFiles.EXTERNAL_TEXTS => await RowsStamp
                .ReadAsync(dbCtx, dbCtx.GamedataTexts, ct)
                .ConfigureAwait(false),
            // Who gets which theme changes what the variables give too, a text staff change takes a
            // theme's text of it away (text.overrides), and a schedule of the reception moving on
            // takes the promo whose time is over away.
            GamedataFiles.EXTERNAL_VARIABLES => (
                await RowsStamp.ReadAsync(dbCtx, dbCtx.GamedataVariables, ct).ConfigureAwait(false),
                await ThemeRows.StampAsync(dbCtx, ct).ConfigureAwait(false),
                await RowsStamp.ReadAsync(dbCtx, dbCtx.GamedataTexts, ct).ConfigureAwait(false),
                await HotelViewCodesAsync(dbCtx, now, ct).ConfigureAwait(false)
            ),
            GamedataFiles.BADGE_PARTS => GamedataBytes.Hash(
                (await BadgePartsAsync(dbCtx, ct).ConfigureAwait(false)).Content
            ),
            _ => null,
        };

    /// <summary>The promos and backgrounds of the reception in use (<see cref="HotelViewInUse.Codes"/>), by its schedules' rows.</summary>
    private static async Task<string> HotelViewCodesAsync(
        TurboDbContext dbCtx,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var rows = await dbCtx
            .GamedataVariables.AsNoTracking()
            .Where(x => HotelViewInUse.DECIDED_BY.Contains(x.Key))
            .ToDictionaryAsync(x => x.Key, x => x.Value, StringComparer.Ordinal, ct)
            .ConfigureAwait(false);

        return HotelViewInUse
            .From(key => ExternalVariablesFile.TextOf(rows.GetValueOrDefault(key)), now)
            .Codes;
    }

    private sealed record Stamped(object? Stamp, DateTimeOffset At);

    private async Task<GamedataFileContent> BuildAsync(
        string file,
        bool force,
        CancellationToken ct
    )
    {
        var inputs = await InputsAsync(file, ct).ConfigureAwait(false);
        var stamp = await StampAsync(file, ct).ConfigureAwait(false);

        await _building.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            // Whoever waited behind a build that has just finished takes that build.
            var version = VersionOf(file);

            if (
                !force
                && _current.TryGetValue(file, out var built)
                && built.IsFor(version, inputs, stamp)
            )
                return built.Content;

            var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbCtxScope = dbCtx.ConfigureAwait(false);

            var withheld =
                file == GamedataFiles.EXTERNAL_TEXTS
                    ? await WithheldAsync(dbCtx, GamedataRecordType.Text, ct).ConfigureAwait(false)
                    : [];
            var madeFrom = await MadeFromAsync(dbCtx, file, inputs, stamp, withheld, ct)
                .ConfigureAwait(false);

            GamedataFileContent Current(GamedataBuildEntity row)
            {
                var result = new GamedataFileContent(row.ToSnapshot(), row.Content);

                _current[file] = new Build(version, inputs, stamp, result);

                return result;
            }

            if (
                !force
                && madeFrom is not null
                && await dbCtx
                    .GamedataBuilds.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.File == file && x.MadeFrom == madeFrom, ct)
                    .ConfigureAwait(false)
                    is { } same
            )
                return Current(same);

            var (content, count) = file switch
            {
                GamedataFiles.FURNITURE_DATA => await FurnitureDataAsync(
                        dbCtx,
                        (FurnitureOfferCatalog.Stamps)inputs!,
                        ct
                    )
                    .ConfigureAwait(false),
                GamedataFiles.PRODUCT_DATA => await ProductDataAsync(dbCtx, ct)
                    .ConfigureAwait(false),
                GamedataFiles.FIGURE_DATA => await FigureDataAsync(dbCtx, ct).ConfigureAwait(false),
                GamedataFiles.BADGE_PARTS => await BadgePartsAsync(dbCtx, ct).ConfigureAwait(false),
                GamedataFiles.FIGURE_MAP => await FigureMapAsync(dbCtx, ct).ConfigureAwait(false),
                GamedataFiles.EFFECT_MAP => await EffectMapAsync(dbCtx, ct).ConfigureAwait(false),
                GamedataFiles.EXTERNAL_VARIABLES => await ExternalVariablesAsync(
                        dbCtx,
                        ((ExternalVariablesFile.Inputs)inputs!).Addresses,
                        ct
                    )
                    .ConfigureAwait(false),
                _ => await ExternalTextsAsync(dbCtx, withheld, ct).ConfigureAwait(false),
            };
            var hash = GamedataBytes.Hash(content.Span);

            var row = await dbCtx
                .GamedataBuilds.AsNoTracking()
                .FirstOrDefaultAsync(x => x.File == file && x.Hash == hash, ct)
                .ConfigureAwait(false);

            if (row is null)
            {
                row = new GamedataBuildEntity
                {
                    File = file,
                    Hash = hash,
                    Content = GamedataBytes.Compress(content.Span),
                    Size = content.Length,
                };

                dbCtx.GamedataBuilds.Add(row);

                try
                {
                    await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
                }
                catch (DbUpdateException ex)
                {
                    // Another silo kept the same build a moment before; it is the same content.
                    logger.LogDebug(
                        ex,
                        "Gamedata build {File} {Hash} was kept by another silo first",
                        file,
                        hash
                    );
                }

                await PruneAsync(dbCtx, file, hash, ct).ConfigureAwait(false);

                logger.LogInformation(
                    "Built {File} {Hash}: {Count} entries, {Size} bytes",
                    file,
                    hash,
                    count,
                    content.Length
                );
            }

            if (madeFrom is not null)
                await KeepOriginAsync(dbCtx, file, hash, madeFrom, ct).ConfigureAwait(false);

            return Current(row);
        }
        finally
        {
            _building.Release();
        }
    }

    /// <summary>
    /// What the file is made from now (<see cref="BuildOrigin"/>), for the files made from a whole
    /// table; null for the others, which are small and quicker to build than to tell apart. It holds
    /// everything the file's build reads: something new a build takes goes in here too, or a server
    /// started again serves the file from before it changed.
    /// </summary>
    private static Task<string?> MadeFromAsync(
        TurboDbContext dbCtx,
        string file,
        object? inputs,
        object? stamp,
        Dictionary<string, string> withheld,
        CancellationToken ct
    ) =>
        file switch
        {
            GamedataFiles.FURNITURE_DATA => BuildOrigin.OfAsync<FurnitureDefinitionEntity>(
                dbCtx,
                stamp,
                ((FurnitureOfferCatalog.Stamps)inputs!).InOrder(),
                ct
            ),
            GamedataFiles.PRODUCT_DATA => BuildOrigin.OfAsync<GamedataProductEntity>(
                dbCtx,
                stamp,
                besides: null,
                ct
            ),
            GamedataFiles.FIGURE_DATA => BuildOrigin.OfAsync(
                dbCtx,
                FigureRows.TABLES,
                stamp,
                besides: null,
                ct
            ),
            GamedataFiles.EXTERNAL_TEXTS => BuildOrigin.OfAsync<GamedataTextEntity>(
                dbCtx,
                stamp,
                new SortedDictionary<string, string>(withheld, StringComparer.Ordinal),
                ct
            ),
            _ => Task.FromResult<string?>(null),
        };

    /// <summary>
    /// Keeps what the build was made from with it, and with no other: a file built again by hand
    /// (<see cref="RebuildAsync"/>) takes the place of the one a restart would have found.
    /// </summary>
    private async Task KeepOriginAsync(
        TurboDbContext dbCtx,
        string file,
        string hash,
        string madeFrom,
        CancellationToken ct
    )
    {
        try
        {
            await dbCtx
                .GamedataBuilds.Where(x =>
                    x.File == file && (x.Hash == hash || x.MadeFrom == madeFrom)
                )
                .ExecuteUpdateAsync(
                    x => x.SetProperty(y => y.MadeFrom, y => y.Hash == hash ? madeFrom : null),
                    ct
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // The build is kept and served; the next start makes it again.
            logger.LogError(ex, "Keeping what {File} {Hash} was made from failed", file, hash);
        }
    }

    private async Task<(ReadOnlyMemory<byte> Content, int Count)> FurnitureDataAsync(
        TurboDbContext dbCtx,
        FurnitureOfferCatalog.Stamps stamps,
        CancellationToken ct
    )
    {
        IAsyncEnumerable<FurnitureDefinitionEntity> OfTypeAsync(ProductType type) =>
            dbCtx
                .FurnitureDefinitions.AsNoTracking()
                .Where(x => x.ProductType == type)
                .OrderBy(x => x.SpriteId)
                .ThenBy(x => x.Id)
                .AsAsyncEnumerable();

        return await FurnitureDataWriter
            .WriteAsync(
                OfTypeAsync(ProductType.Floor),
                OfTypeAsync(ProductType.Wall),
                stamps.Offers,
                stamps.BuildersClubOffers,
                _current.TryGetValue(GamedataFiles.FURNITURE_DATA, out var last)
                    ? (int)last.Content.File.Size + FURNITURE_DATA_ROOM
                    : 0,
                ct
            )
            .ConfigureAwait(false);
    }

    private static async Task<(byte[] Content, int Count)> ProductDataAsync(
        TurboDbContext dbCtx,
        CancellationToken ct
    )
    {
        var products = await dbCtx
            .GamedataProducts.AsNoTracking()
            .Select(x => new
            {
                x.Code,
                x.Name,
                x.Description,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return (
            ProductDataFile.Write(products.Select(x => (x.Code, x.Name, x.Description))),
            products.Count
        );
    }

    private static async Task<(byte[] Content, int Count)> FigureDataAsync(
        TurboDbContext dbCtx,
        CancellationToken ct
    )
    {
        var records = await FigureRows.ReadAllAsync(dbCtx, ct).ConfigureAwait(false);

        return (FigureDataFile.Write(records), records.Count(x => x.Item1 == FigureRecordKind.Set));
    }

    private static async Task<(byte[] Content, int Count)> BadgePartsAsync(
        TurboDbContext dbCtx,
        CancellationToken ct
    )
    {
        var parts = await dbCtx
            .GuildBadgeParts.AsNoTracking()
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var colors = await dbCtx.GuildColors.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);

        return (BadgePartsFile.Write(parts, colors), parts.Count);
    }

    /// <summary>
    /// FigureMap.json from every clothing bundle with a file, each with the parts it is listed
    /// for (<c>figure_parts</c>): those Habbo's figure map lists under it, or - for one of the
    /// hotel's own - every part its file holds. A part is listed under one library only.
    /// </summary>
    private static async Task<(byte[] Content, int Count)> FigureMapAsync(
        TurboDbContext dbCtx,
        CancellationToken ct
    )
    {
        var rows = await BundleRowsAsync(dbCtx, AssetBundleKind.Figure, ct).ConfigureAwait(false);
        var parts = (
            await dbCtx
                .FigureParts.AsNoTracking()
                .Where(x => x.Library != null && x.Listed)
                .OrderBy(x => x.Id)
                .Select(x => new
                {
                    x.Library,
                    x.Type,
                    x.Number,
                })
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToLookup(x => x.Library!, x => (x.Type, x.Number), StringComparer.OrdinalIgnoreCase);

        return (
            ClientMaps.WriteFigureMap(rows.Select(x => (x.Name, x.Revision, parts[x.Name]))),
            rows.Count
        );
    }

    /// <summary>
    /// EffectMap.json from every effect bundle with a file: the effect it is
    /// (<c>avatar_effects</c>), under that effect's number, and what Habbo's effect map lists a
    /// library with that is no numbered effect (a dance).
    /// </summary>
    private static async Task<(byte[] Content, int Count)> EffectMapAsync(
        TurboDbContext dbCtx,
        CancellationToken ct
    )
    {
        var rows = await BundleRowsAsync(dbCtx, AssetBundleKind.Effect, ct).ConfigureAwait(false);
        var byName = rows.ToLookup(x => x.Name, AssetBundleNumbers.NAMES);
        var effects = (
            await dbCtx
                .AvatarEffects.AsNoTracking()
                .OrderBy(x => x.Id)
                .Select(x => new { x.Id, x.Library })
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            .SelectMany(x => byName[x.Library].Select(row => (x.Id, row.Name, row.Revision)))
            .ToList();
        var others = rows.Where(x => x.MapEntries is not null)
            .Select(x => (x.Name, x.Revision, x.MapEntries!))
            .ToList();

        return (
            ClientMaps.WriteEffectMap(effects, others),
            effects.Count + others.Sum(x => ClientMaps.Count(x.Item3))
        );
    }

    private static Task<List<BundleRow>> BundleRowsAsync(
        TurboDbContext dbCtx,
        AssetBundleKind kind,
        CancellationToken ct
    ) =>
        dbCtx
            .AssetBundles.AsNoTracking()
            .Where(x => x.Kind == kind && x.Hash != null)
            .OrderBy(x => x.Name)
            .Select(x => new BundleRow(x.Name, x.Revision, x.Hash, x.MapEntries))
            .ToListAsync(ct);

    private sealed record BundleRow(
        string Name,
        string? Revision,
        string? Hash,
        string? MapEntries
    );

    /// <summary>The hotel's texts, but a plugin's own while it isn't loaded (<see cref="WithheldAsync"/>).</summary>
    private static async Task<(byte[] Content, int Count)> ExternalTextsAsync(
        TurboDbContext dbCtx,
        Dictionary<string, string> withheld,
        CancellationToken ct
    )
    {
        var texts = (
            await dbCtx
                .GamedataTexts.AsNoTracking()
                .Select(x => new { x.Key, x.Value })
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            .Where(x => !(withheld.TryGetValue(x.Key, out var value) && value == x.Value))
            .ToList();

        return (ExternalTextsFile.Write(texts.Select(x => (x.Key, x.Value))), texts.Count);
    }

    /// <summary>
    /// The values the plugins that aren't loaded here gave, by key: a row still holding one is the
    /// plugin's own (<see cref="GamedataPluginValueEntity"/>), and is left out of the client's file
    /// until the plugin loads again, so a theme turned off or uninstalled with its data kept never
    /// points clients at files that are no longer served. A row the hotel changed is its own and
    /// stays.
    /// </summary>
    private async Task<Dictionary<string, string>> WithheldAsync(
        TurboDbContext dbCtx,
        GamedataRecordType type,
        CancellationToken ct
    )
    {
        var owned = await dbCtx
            .GamedataPluginValues.AsNoTracking()
            .Where(x => x.RecordType == type)
            .Select(x => new
            {
                x.PluginKey,
                x.Key,
                x.Value,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return owned
            .Where(x => !plugins.IsLoaded(x.PluginKey))
            .ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
    }

    /// <summary>
    /// The hotel's variables, each that follows a setting or a file written with what it follows
    /// (<see cref="ExternalVariablesFile.Resolve"/>), but a plugin's own while it isn't loaded
    /// (<see cref="WithheldAsync"/>), and without the reception's promos and background sets that no
    /// schedule shows now or later (<see cref="HotelViewInUse"/>), which the client never reads.
    /// </summary>
    private async Task<(byte[] Content, int Count)> ExternalVariablesAsync(
        TurboDbContext dbCtx,
        ExternalVariablesFile.Addresses addresses,
        CancellationToken ct
    )
    {
        var variables = await HotelVariablesAsync(dbCtx, addresses, ct).ConfigureAwait(false);
        var themes = await ThemesAsync(dbCtx, ct).ConfigureAwait(false);
        var reception = HotelViewInUse.From(
            key => ExternalVariablesFile.TextOf(variables.GetValueOrDefault(key)),
            time.GetUtcNow()
        );

        foreach (var key in variables.Keys.Where(x => !reception.Has(x)).ToList())
            variables.Remove(key);

        // The default theme's look (every Live theme's with none): a session drawing another is
        // given its own merged variables (ThemeVariablesAsync).
        var defaultTheme = ThemeChains.DefaultOf(themes.Values);
        var include = ThemeChains.Includes(defaultTheme, themes);
        var texts = new ThemeTexts(
            await StaffTextsAsync(dbCtx, ct).ConfigureAwait(false),
            DepthIn(defaultTheme, themes)
        );

        foreach (var key in ExternalVariablesFile.MERGED)
        {
            if (
                MergedOf(key, variables.GetValueOrDefault(key), include, texts, log: true) is
                { } value
            )
                variables[key] = value;
            else
                variables.Remove(key);
        }

        // The zone every room starts in stays one a room can be set back to.
        if (variables.TryGetValue(ExternalVariablesFile.WIRED_TIMEZONES, out var timezones))
            variables[ExternalVariablesFile.WIRED_TIMEZONES] =
                ExternalVariablesFile.WithRoomTimezone(timezones);

        // Where a client asks for its own theme before it connects, while a player may draw
        // another than the default: a theme in development, or one players may choose. Its login
        // ticket goes there, so a row that names the address (written before it was refused, or
        // brought back by an undo) never reaches the file.
        variables.Remove(ExternalVariablesFile.THEME_SESSION_URL);

        if (themes.Values.Any(x => x.Status == ThemeStatus.Development || x.Selectable))
            variables[ExternalVariablesFile.THEME_SESSION_URL] =
                ExternalVariablesFile.ThemeSessionAddress(addresses);

        return (
            ExternalVariablesFile.Write(variables.Select(x => (x.Key, x.Value))),
            variables.Count
        );
    }

    /// <summary>The themes the hotel has, with who gets each.</summary>
    private async Task<IReadOnlyDictionary<string, ThemeAudience>> ThemesAsync(
        TurboDbContext dbCtx,
        CancellationToken ct
    ) =>
        ThemeRows.Themes(
            plugins.Themes(),
            await ThemeRows.ReadAsync(dbCtx, ct).ConfigureAwait(false)
        );

    /// <summary>
    /// A merged variable for a client given the plugins <paramref name="include"/> takes: their parts,
    /// with the hotel's own entries over them while the hotel's own theme is one of them (the template
    /// libraries the hotel points at are its own whatever the theme); null for nothing.
    /// </summary>
    private string? MergedOf(
        string key,
        string? hotel,
        Func<string, bool> include,
        ThemeTexts texts,
        bool log
    )
    {
        var own =
            include(ThemeChains.HOTEL)
            || string.Equals(key, ExternalVariablesFile.TEMPLATE_BUNDLES, StringComparison.Ordinal)
                ? hotel
                : null;
        var owned = plugins.OwnedPartsOf(key, include);

        // A theme's text of a key staff changed is the hotel's text, not the theme's; of two themes
        // of the chain giving one key, the nearer one's is drawn.
        if (string.Equals(key, ExternalVariablesFile.TEXT_OVERRIDES, StringComparison.Ordinal))
            owned =
            [
                .. owned
                    .OrderBy(x => texts.Depth(x.Plugin))
                    .Select(x =>
                        (
                            x.Plugin,
                            Part: ExternalVariablesFile.WithoutKeys(x.Part, texts.Staff.Contains)
                        )
                    )
                    .Where(x => ExternalVariablesFile.KeysOf(x.Part).Any()),
            ];

        if (owned.Count == 0)
            return own;

        // Two plugins naming one entry (one template library each overriding) cannot both
        // win: the first's is used, and staff are told which, rather than it being silent.
        if (log)
            foreach (var (entry, owners) in ExternalVariablesFile.Collisions(owned))
                logger.LogWarning(
                    "Plugins {Plugins} all set {Entry} of {Variable}; {First}'s is used",
                    string.Join(", ", owners),
                    entry,
                    key,
                    owners[0]
                );

        return ExternalVariablesFile.Merge(owned.Select(x => x.Part), own);
    }

    /// <summary>What the themes' texts are merged by: the keys staff made the hotel's, and each plugin's place in the chain.</summary>
    private sealed record ThemeTexts(IReadOnlySet<string> Staff, Func<string, int> Depth);

    /// <summary>A plugin's place in <paramref name="theme"/>'s chain: the theme 0, what it extends 1, ...; any other after them.</summary>
    private static Func<string, int> DepthIn(
        string? theme,
        IReadOnlyDictionary<string, ThemeAudience> themes
    )
    {
        var depth = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var key = theme;

        while (key is not null && depth.Count < 8 && depth.TryAdd(key, depth.Count))
            key = themes.TryGetValue(key, out var at) ? at.Extends : null;

        return plugin => depth.TryGetValue(plugin, out var at) ? at : int.MaxValue;
    }

    /// <summary>
    /// The keys of the themes' texts (<see cref="ExternalVariablesFile.TEXT_OVERRIDES"/>) that staff
    /// made the hotel's own: the hotel has a text for the key that isn't Habbo's as last taken in (one
    /// Habbo has none of included). A key the hotel has no text of, or still Habbo's, is the theme's.
    /// </summary>
    private async Task<IReadOnlySet<string>> StaffTextsAsync(
        TurboDbContext dbCtx,
        CancellationToken ct
    )
    {
        var keys = plugins
            .OwnedPartsOf(ExternalVariablesFile.TEXT_OVERRIDES)
            .SelectMany(x => ExternalVariablesFile.KeysOf(x.Part))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (keys.Count == 0)
            return new HashSet<string>(StringComparer.Ordinal);

        var hotel = await dbCtx
            .GamedataTexts.AsNoTracking()
            .Where(x => keys.Contains(x.Key))
            .Select(x => new { x.Key, x.Value })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var hotelKeys = hotel.Select(x => x.Key).ToList();
        var habbo = await dbCtx
            .HabboTexts.AsNoTracking()
            .Where(x => hotelKeys.Contains(x.Key))
            .ToDictionaryAsync(x => x.Key, x => x.Value, StringComparer.Ordinal, ct)
            .ConfigureAwait(false);

        return hotel
            .Where(x => !habbo.TryGetValue(x.Key, out var value) || value != x.Value)
            .Select(x => x.Key)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The newest looks found by revision (<see cref="FindLook"/>): what a client was sent and is yet to read.</summary>
    private const int LOOKS_KEPT = 64;

    private readonly ConcurrentDictionary<ThemeKey, ThemeBuild> _themeBuilds = new();
    private readonly ConcurrentDictionary<string, ThemeLook> _lookRevisions = new(
        StringComparer.Ordinal
    );
    private readonly ConcurrentQueue<string> _lookOrder = new();

    // Null includes every Live theme; an empty named chain does not. They must not alias.
    private readonly record struct ThemeKey(string? Value)
    {
        public bool Equals(ThemeKey other) =>
            string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

        public override int GetHashCode() =>
            Value is null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(Value);
    }

    private sealed record ThemeBuild(int Version, object? Inputs, object? Stamp, ThemeView View)
    {
        private int _remembered;

        public bool TryRemember() => Interlocked.CompareExchange(ref _remembered, 1, 0) == 0;
    }

    /// <summary>The session projection of the canonical theme build; null for the default file's theme.</summary>
    public async Task<IReadOnlyDictionary<string, string>?> ThemeVariablesAsync(
        string? theme,
        CancellationToken ct
    ) => (await MaterializeThemeAsync(theme, ct).ConfigureAwait(false)).View.SessionVariables;

    /// <summary>The complete look from the canonical theme build, including the hotel's texts address.</summary>
    public async Task<ThemeLook> ThemeLookAsync(string? theme, CancellationToken ct) =>
        (await ThemeViewAsync(theme, ct).ConfigureAwait(false)).Look;

    /// <summary>
    /// Materializes both projections together for these inputs. Session initialization takes the
    /// variables and revision together; live reload and legacy readers share the same build.
    /// </summary>
    public async Task<ThemeView> ThemeViewAsync(string? theme, CancellationToken ct)
    {
        var built = await MaterializeThemeAsync(theme, ct).ConfigureAwait(false);
        var look = built.View.Look;
        // Variables-only readers never retained revisions before this shared build cache.
        // Retain a build on its first view/look request, including after a variables-only cache hit.
        if (built.TryRemember() && _lookRevisions.TryAdd(look.Revision, look))
        {
            _lookOrder.Enqueue(look.Revision);
            while (_lookOrder.Count > LOOKS_KEPT && _lookOrder.TryDequeue(out var old))
                _lookRevisions.TryRemove(old, out _);
        }
        return built.View;
    }

    private async Task<ThemeBuild> MaterializeThemeAsync(string? theme, CancellationToken ct)
    {
        const string file = GamedataFiles.EXTERNAL_VARIABLES;
        var inputs = await InputsAsync(file, ct).ConfigureAwait(false);
        var stamp = await StampAsync(file, ct).ConfigureAwait(false);
        var version = VersionOf(file);
        var identity = new ThemeKey(theme);
        var key = theme ?? string.Empty;

        if (
            _themeBuilds.TryGetValue(identity, out var built)
            && built.Version == version
            && Equals(built.Inputs, inputs)
            && Equals(built.Stamp, stamp)
        )
            return built;

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);
        var themes = await ThemesAsync(dbCtx, ct).ConfigureAwait(false);
        var hotel = await HotelVariablesAsync(
                dbCtx,
                ((ExternalVariablesFile.Inputs)inputs!).Addresses,
                ct
            )
            .ConfigureAwait(false);
        var include = ThemeChains.Includes(theme, themes);
        var texts = new ThemeTexts(
            await StaffTextsAsync(dbCtx, ct).ConfigureAwait(false),
            DepthIn(theme, themes)
        );
        var merged = ExternalVariablesFile.MERGED.ToDictionary(
            x => x,
            x => MergedOf(x, hotel.GetValueOrDefault(x), include, texts, log: false) ?? "{}",
            StringComparer.Ordinal
        );
        var variables = new SortedDictionary<string, string>(merged, StringComparer.Ordinal);
        if (hotel.TryGetValue(ExternalVariablesFile.EXTERNAL_TEXTS_URL, out var textsUrl))
            variables[ExternalVariablesFile.EXTERNAL_TEXTS_URL] = textsUrl;

        var look = new ThemeLook(key, RevisionOf(key, variables), variables);
        var view = new ThemeView(
            look,
            string.Equals(
                theme,
                ThemeChains.DefaultOf(themes.Values),
                StringComparison.OrdinalIgnoreCase
            )
                ? null
                : merged
        );
        var materialized = new ThemeBuild(version, inputs, stamp, view);
        _themeBuilds[identity] = materialized;
        return materialized;
    }

    /// <summary>A look built lately (<see cref="ThemeLookAsync"/>), by its revision; null for one not kept.</summary>
    public ThemeLook? FindLook(string revision) =>
        _lookRevisions.TryGetValue(revision, out var look) ? look : null;

    /// <summary>The revision of a look: the same theme and variables, the same revision, on every silo.</summary>
    private static string RevisionOf(
        string theme,
        IEnumerable<KeyValuePair<string, string>> variables
    )
    {
        var text = new System.Text.StringBuilder(theme).Append('\n');

        foreach (var (key, value) in variables)
            text.Append(key).Append('=').Append(value).Append('\n');

        return Convert.ToHexStringLower(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(text.ToString())
            )
        )[..24];
    }

    /// <summary>The hotel's own variables, each written with what it follows, but a plugin's own while it isn't loaded.</summary>
    private async Task<Dictionary<string, string>> HotelVariablesAsync(
        TurboDbContext dbCtx,
        ExternalVariablesFile.Addresses addresses,
        CancellationToken ct
    )
    {
        var withheld = await WithheldAsync(dbCtx, GamedataRecordType.Variable, ct)
            .ConfigureAwait(false);
        var rows = (
            await dbCtx
                .GamedataVariables.AsNoTracking()
                .Select(x => new
                {
                    x.Key,
                    x.Value,
                    x.SettingPath,
                    x.LinkedFile,
                })
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            .Where(x =>
                !(
                    x.SettingPath is null
                    && x.LinkedFile is null
                    && withheld.TryGetValue(x.Key, out var value)
                    && value == x.Value
                )
            )
            .ToList();

        var variables = rows.ToDictionary(
            x => x.Key,
            x =>
                ExternalVariablesFile.Resolve(
                    x.Value,
                    x.SettingPath,
                    x.LinkedFile,
                    addresses,
                    settings
                ),
            StringComparer.Ordinal
        );

        return variables;
    }

    /// <summary>Removes the builds older than the ones kept, never the current one.</summary>
    private async Task PruneAsync(
        TurboDbContext dbCtx,
        string file,
        string currentHash,
        CancellationToken ct
    )
    {
        try
        {
            var old = await dbCtx
                .GamedataBuilds.Where(x => x.File == file && x.Hash != currentHash)
                .OrderByDescending(x => x.Id)
                .Skip(_config.KeepBuilds)
                .Select(x => x.Id)
                .ToListAsync(ct)
                .ConfigureAwait(false);

            if (old.Count > 0)
                await dbCtx
                    .GamedataBuilds.Where(x => old.Contains(x.Id))
                    .ExecuteDeleteAsync(ct)
                    .ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // The new build is kept; old ones go next time.
            logger.LogError(ex, "Removing old {File} builds failed", file);
        }
    }

    private static void RequireKnown(string file)
    {
        if (!GamedataFiles.IsKnown(file))
            throw new ArgumentException(
                $"{file} is not a gamedata file the hotel builds.",
                nameof(file)
            );
    }

    private sealed record Build(
        int Version,
        object? Inputs,
        object? Stamp,
        GamedataFileContent Content
    )
    {
        public bool IsFor(int version, object? inputs, object? stamp) =>
            Version == version && Equals(Inputs, inputs) && Equals(Stamp, stamp);
    }
}
