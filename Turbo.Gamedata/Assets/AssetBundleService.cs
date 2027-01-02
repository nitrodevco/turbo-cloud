using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Assets;
using Turbo.Assets.Conversion;
using Turbo.Assets.Hab;
using Turbo.Assets.Nitro;
using Turbo.Assets.Swf;
using Turbo.Database.Context;
using Turbo.Database.Entities.Assets;
using Turbo.Database.Extensions;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Effects;
using Turbo.Gamedata.Figures;
using Turbo.Gamedata.Files;
using Turbo.Gamedata.Pets;
using Turbo.Habbo.Libraries;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// <see cref="IAssetBundleService"/> over the <c>asset_bundles</c> rows and the store's folder.
/// Whether a bundle is used is worked out from the furniture definitions and pet breeds as they
/// are when asked (<see cref="AssetBundleUsage"/>), and the numbers that load it from the rows
/// that hold them (<see cref="AssetBundleNumbers"/>).
/// </summary>
internal sealed partial class AssetBundleService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IOptions<AssetBundleConfig> config,
    IAssetBundleStore store,
    AssetBundleChecks checks,
    FigureLibraries figureLibraries,
    EffectLibraries effectLibraries,
    PetLibraries petLibraries,
    TimeProvider time,
    ILogger<IAssetBundleService> logger,
    IPackRetry? retry = null
) : IAssetBundleService
{
    private const string SWF = ".swf";
    private const string HAB = ".hab";

    /// <summary>The template bundle the effects' icons are in, and what each is named there.</summary>
    private const string EFFECT_ICON_LIBRARY = "habbo-inventory-com";
    private const string EFFECT_ICON_PREFIX = EFFECT_ICON_LIBRARY + "-fx_icon_";

    // Habbo's are well under a kilobyte; anything this big is not an icon.
    private const long EFFECT_ICON_MAX_BYTES = 256 * 1024;

    public long UploadMaxBytes => UploadMaxBytesOf(config.Value);

    internal static long UploadMaxBytesOf(AssetBundleConfig config) =>
        Math.Max(1L, config.UploadMaxMegabytes) * 1024 * 1024;

    public async Task<AssetOverview> GetOverviewAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var counts = await dbCtx
            .AssetBundles.AsNoTracking()
            .GroupBy(x => x.Kind)
            .Select(g => new
            {
                Kind = g.Key,
                Bundles = g.Count(x => x.Hash != null),
                Failed = g.Count(x => x.Error != null),
                Bytes = g.Sum(x => x.Hash != null ? x.Size : 0L),
                UpdatedAt = g.Max(x =>
                    x.Hash != null && x.Source == AssetBundleSource.Habbo
                        ? (DateTime?)x.UpdatedAt
                        : null
                ),
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var targets = await dbCtx
            .AssetPublishTargets.AsNoTracking()
            .CountAsync(ct)
            .ConfigureAwait(false);
        var found = (await checks.RunAsync(ct).ConfigureAwait(false))
            .Where(x => x.Count > 0)
            .ToList();

        return new AssetOverview
        {
            Directory = store.Root,
            Kinds =
            [
                .. Enum.GetValues<AssetBundleKind>()
                    .Select(kind =>
                        counts.FirstOrDefault(x => x.Kind == kind) is { } count
                            ? new AssetKindSummary
                            {
                                Kind = kind,
                                Bundles = count.Bundles,
                                Failed = count.Failed,
                                Bytes = count.Bytes,
                                UpdatedAt = count.UpdatedAt,
                            }
                            : new AssetKindSummary
                            {
                                Kind = kind,
                                Bundles = 0,
                                Failed = 0,
                                Bytes = 0,
                            }
                    ),
            ],
            Errors = found.Count(x => x.Severity == AssetCheckSeverity.Error),
            Warnings = found.Count(x => x.Severity == AssetCheckSeverity.Warning),
            Targets = targets,
        };
    }

    public async Task<AssetBundlePage> ListAsync(
        AssetBundleKind? kind,
        string? query,
        AssetBundleStatusFilter status,
        int page,
        CancellationToken ct
    )
    {
        var pageSize = Math.Max(1, config.Value.PageSize);
        var skip = Math.Max(0, page) * pageSize;

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var usage = await AssetBundleUsage.LoadAsync(dbCtx, kind, ct).ConfigureAwait(false);
        var numbers = await AssetBundleNumbers.LoadAsync(dbCtx, kind, ct).ConfigureAwait(false);
        var rows = Filter(dbCtx, kind, query, status);
        List<AssetBundleEntity> items;
        int total;

        if (status == AssetBundleStatusFilter.Unused)
        {
            // Whether a bundle is used is not a column, so the candidates are sorted out here.
            var unused = (
                await rows.Where(x =>
                        x.Kind == AssetBundleKind.Furniture || x.Kind == AssetBundleKind.Pet
                    )
                    .Select(x => new
                    {
                        x.Id,
                        x.Kind,
                        x.Name,
                    })
                    .ToListAsync(ct)
                    .ConfigureAwait(false)
            )
                .Where(x => !usage.IsUsed(x.Kind, x.Name, numbers))
                .OrderBy(x => x.Kind)
                .ThenBy(x => x.Name, StringComparer.Ordinal)
                .ToList();
            var ids = unused.Skip(skip).Take(pageSize).Select(x => x.Id).ToList();
            var byId = (
                await dbCtx
                    .AssetBundles.AsNoTracking()
                    .Where(x => ids.Contains(x.Id))
                    .ToListAsync(ct)
                    .ConfigureAwait(false)
            ).ToDictionary(x => x.Id);

            total = unused.Count;
            items = [.. ids.Where(byId.ContainsKey).Select(x => byId[x])];
        }
        else
        {
            total = await rows.CountAsync(ct).ConfigureAwait(false);
            items = await rows.OrderBy(x => x.Kind)
                .ThenBy(x => x.Name)
                .ThenBy(x => x.Id)
                .Skip(skip)
                .Take(pageSize)
                .ToListAsync(ct)
                .ConfigureAwait(false);
        }

        return new AssetBundlePage
        {
            Items =
            [
                .. items.Select(x =>
                    x.ToSnapshot(usage.IsUsed(x.Kind, x.Name, numbers), numbers.Of(x.Kind, x.Name))
                ),
            ],
            Total = total,
            PageSize = pageSize,
        };
    }

    public async Task<AssetBundleDetail?> GetAsync(
        AssetBundleKind kind,
        string name,
        CancellationToken ct
    )
    {
        if (!store.IsValidName(kind, name))
            return null;

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var row = await FindAsync(dbCtx.AssetBundles.AsNoTracking(), kind, name, ct)
            .ConfigureAwait(false);

        if (row is null)
            return null;

        return new AssetBundleDetail
        {
            Bundle = await SnapshotAsync(dbCtx, row, ct).ConfigureAwait(false),
            Path = store.PathOf(kind, name),
            Files = row.Hash is null ? [] : FilesOf(kind, name),
            EffectDurationSeconds =
                kind == AssetBundleKind.Effect
                    ? await dbCtx
                        .AvatarEffects.AsNoTracking()
                        .Where(x => x.Library == name)
                        .Select(x => x.DurationSeconds)
                        .FirstOrDefaultAsync(ct)
                        .ConfigureAwait(false)
                    : null,
        };
    }

    public async Task<bool> SetEffectDurationAsync(
        int effectId,
        int? seconds,
        PlayerId player,
        CancellationToken ct
    )
    {
        // The client divides by it.
        if (seconds < 1)
            throw new ArgumentException("An effect lasts a second at least.");

        if (!await effectLibraries.SetDurationAsync(effectId, seconds, ct).ConfigureAwait(false))
            return false;

        logger.LogInformation(
            "Player {PlayerId} set the length of effect {EffectId} to {Seconds} seconds",
            player,
            effectId,
            seconds
        );

        return true;
    }

    public async Task<string?> GetFilePathAsync(
        AssetBundleKind kind,
        string name,
        CancellationToken ct
    )
    {
        if (!store.IsValidName(kind, name))
            return null;

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var hasFile = await dbCtx
            .AssetBundles.AsNoTracking()
            .AnyAsync(x => x.Kind == kind && x.Name == name && x.Hash != null, ct)
            .ConfigureAwait(false);
        var path = store.FullPathOf(kind, name);

        return hasFile && File.Exists(path) ? path : null;
    }

    public async Task<ImmutableDictionary<int, byte[]>> GetEffectIconsAsync(CancellationToken ct)
    {
        var icons = ImmutableDictionary.CreateBuilder<int, byte[]>();

        if (
            await GetFilePathAsync(AssetBundleKind.Template, EFFECT_ICON_LIBRARY, ct)
                .ConfigureAwait(false)
            is not { } path
        )
            return icons.ToImmutable();

        try
        {
            var zip = await ZipFile.OpenReadAsync(path, ct).ConfigureAwait(false);
            await using var zipScope = zip.ConfigureAwait(false);

            foreach (var entry in zip.Entries)
            {
                if (
                    !entry.FullName.StartsWith(EFFECT_ICON_PREFIX, StringComparison.Ordinal)
                    || !entry.FullName.EndsWith(".png", StringComparison.Ordinal)
                    || entry.Length > EFFECT_ICON_MAX_BYTES
                    || !int.TryParse(
                        entry.FullName.AsSpan(
                            EFFECT_ICON_PREFIX.Length,
                            entry.FullName.Length - EFFECT_ICON_PREFIX.Length - ".png".Length
                        ),
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out var id
                    )
                )
                    continue;

                var stream = await entry.OpenAsync(ct).ConfigureAwait(false);
                await using var streamScope = stream.ConfigureAwait(false);
                using var copy = new MemoryStream((int)entry.Length);

                await stream.CopyToAsync(copy, ct).ConfigureAwait(false);
                icons[id] = copy.ToArray();
            }
        }
        catch (InvalidDataException ex)
        {
            logger.LogWarning(ex, "The effect icons in {Path} could not be read", path);

            return ImmutableDictionary<int, byte[]>.Empty;
        }

        return icons.ToImmutable();
    }

    public async Task<bool> DeleteAsync(
        AssetBundleKind kind,
        string name,
        PlayerId player,
        CancellationToken ct
    )
    {
        if (!store.IsValidName(kind, name))
            return false;

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var row = await FindAsync(dbCtx.AssetBundles, kind, name, ct).ConfigureAwait(false);

        if (row is null)
            return false;

        dbCtx.AssetBundles.Remove(row);
        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
        store.Delete(kind, name);

        // The effect or pet type it was keeps its row: the number stays the library's, should it
        // come back, and is given to no other. Without its file the hotel has not the effect.
        if (kind == AssetBundleKind.Effect)
            await effectLibraries.ChangedAsync(ct).ConfigureAwait(false);

        logger.LogInformation(
            "Player {PlayerId} deleted the asset bundle {Kind} {Name}",
            player,
            kind,
            name
        );

        return true;
    }

    public async Task<AssetBundleSnapshot> UploadAsync(
        AssetBundleKind kind,
        string? name,
        string fileName,
        byte[] data,
        PlayerId player,
        CancellationToken ct
    )
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();

        if (extension is not (SWF or HAB or AssetBundleStore.EXTENSION))
            throw new ArgumentException("A bundle is uploaded as a .swf, .hab or .nitro file.");

        CheckFile(data);
        name = NameOf(name, fileName);

        var bundle = ToBundle(kind, name, extension, data);

        return await KeepAsync(kind, name, bundle, player, ct).ConfigureAwait(false);
    }

    public async Task<AssetUploadResult> UploadFileAsync(
        string? name,
        string fileName,
        byte[] data,
        bool replaceHabbo,
        PlayerId player,
        CancellationToken ct
    )
    {
        var file = await ReadFileAsync(name, fileName, data, ct).ConfigureAwait(false);

        if (file.Kind is not { } kind)
        {
            logger.LogInformation(
                "Player {PlayerId} uploaded {FileName}, which is {File}; it is not taken",
                player,
                fileName,
                file.Gamedata
            );

            return new AssetUploadResult { Gamedata = file.Gamedata };
        }

        if (file.IsHabbo && !replaceHabbo)
            throw new ArgumentException(
                $"{file.Name} is the name of a bundle of Habbo's: give the file another name, or say that Habbo's is to be replaced."
            );

        return new AssetUploadResult
        {
            Bundle = await KeepAsync(kind, file.Name, file.Bundle, player, ct)
                .ConfigureAwait(false),
        };
    }

    public async Task<AssetFileReading> ReadFileAsync(
        string? name,
        string fileName,
        byte[] data,
        CancellationToken ct
    )
    {
        CheckFile(data);

        if (!IsLibrary(data))
            return GamedataFileDetector.Detect(data) is { } file
                ? new AssetFileReading { Gamedata = file }
                : throw new AssetKindUnknownException(
                    $"{fileName} is neither a library (an SWF, a .hab or a .nitro) nor a gamedata file."
                );

        name = NameOf(name, fileName);

        var (kind, bundle) = await DetectAsync(name, fileName, data, ct).ConfigureAwait(false);
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);
        var held = await FindAsync(dbCtx.AssetBundles.AsNoTracking(), kind, name, ct)
            .ConfigureAwait(false);

        return new AssetFileReading
        {
            Kind = kind,
            // As the hotel has it: a library is found by its name whatever the case.
            Name = held?.Name ?? name,
            Bundle = bundle,
            InHotel = held?.Hash is not null,
            IsUnchanged = held?.Hash is { } hash && hash == store.HashOf(bundle),
            IsHabbo =
                held?.Source == AssetBundleSource.Habbo
                || (
                    await HabboLibrariesAsync(dbCtx, [(kind, name)], ct).ConfigureAwait(false)
                ).Count > 0,
        };
    }

    /// <summary>
    /// The library's kind, by what its asset data holds or else by the bundle already of its name,
    /// and the bundle to keep: an avatar library converted again as one, so its shadows go.
    /// </summary>
    private async Task<(AssetBundleKind Kind, byte[] Bundle)> DetectAsync(
        string name,
        string fileName,
        byte[] data,
        CancellationToken ct
    )
    {
        NitroBundle converted;
        AssetBundleKind? kind;

        try
        {
            converted = NitroConverter.Convert(data, name);
            kind = AssetKindDetector.Of(converted.AssetData(name));
        }
        catch (AssetFormatException ex)
        {
            throw new ArgumentException($"The file can't be taken: {ex.Message}", ex);
        }

        kind ??= await KindOfNamedAsync(name, ct).ConfigureAwait(false);

        if (kind is not { } found)
            throw new AssetKindUnknownException(
                $"Nothing in {fileName} says whether it is furniture, a pet, an effect or clothing, and no bundle is named {name}."
            );

        if (NitroBundle.IsNitro(data))
            return (found, data);

        return (
            found,
            AssetTypeOf(found) is null ? converted.Write() : ToBundle(found, name, SWF, data)
        );
    }

    /// <summary>The kind of the one bundle of this name; null when there is none, or one of several kinds.</summary>
    private async Task<AssetBundleKind?> KindOfNamedAsync(string name, CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var kinds = await dbCtx
            .AssetBundles.AsNoTracking()
            .Where(x => x.Name == name)
            .Select(x => x.Kind)
            .Distinct()
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return kinds.Count == 1 ? kinds[0] : null;
    }

    private static bool IsLibrary(byte[] data) =>
        SwfLibrary.IsSwf(data)
        || HabLibrary.IsHab(data)
        || NitroBundle.IsNitro(data)
        || LegacyNitroBundle.IsLegacy(data);

    private void CheckFile(byte[] data)
    {
        if (data.Length == 0)
            throw new ArgumentException("The file is empty.");

        if (data.LongLength > UploadMaxBytes)
            throw new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The file is larger than {config.Value.UploadMaxMegabytes} MB."
                )
            );
    }

    /// <summary>The bundle's name: the one given, or the file's without its extension.</summary>
    private string NameOf(string? name, string fileName)
    {
        name = string.IsNullOrWhiteSpace(name)
            ? Path.GetFileNameWithoutExtension(fileName)
            : name.Trim();

        if (!store.IsValidName(name))
            throw new ArgumentException(
                $"\"{name}\" can't be a bundle's name: use letters, digits, _, - and ."
            );

        return name;
    }

    /// <summary>Writes the bundle and keeps its row as an upload. What packs waited for in it is given.</summary>
    internal async Task<AssetBundleSnapshot> KeepAsync(
        AssetBundleKind kind,
        string name,
        byte[] bundle,
        PlayerId player,
        CancellationToken ct
    )
    {
        ImmutableArray<string> arrived = [];

        if (NUMBERED.Contains(kind))
        {
            try
            {
                arrived = Brings(kind, name, NitroBundle.Read(bundle));

                // A clothing library is kept in the hotel's part numbers (FigureLibraries), an
                // effect library under its effect's number (EffectLibraries).
                bundle = kind switch
                {
                    AssetBundleKind.Figure => await figureLibraries
                        .KeepUploadAsync(name, bundle, ct)
                        .ConfigureAwait(false),
                    AssetBundleKind.Effect => await effectLibraries
                        .KeepUploadAsync(name, bundle, ct)
                        .ConfigureAwait(false),
                    _ => bundle,
                };
            }
            catch (AssetFormatException ex)
            {
                throw new ArgumentException($"The file can't be taken: {ex.Message}", ex);
            }
        }

        var hash = await store.WriteAsync(kind, name, bundle, ct).ConfigureAwait(false);

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var row = await dbCtx
            .KeepUploadAsync(kind, name, hash, bundle.LongLength, time.GetUtcNow().UtcDateTime, ct)
            .ConfigureAwait(false);

        if (kind == AssetBundleKind.Effect)
            await effectLibraries.ChangedAsync(ct).ConfigureAwait(false);
        else if (kind == AssetBundleKind.Pet)
            await petLibraries.KeepUploadAsync(name, ct).ConfigureAwait(false);

        if (retry is not null && arrived.Length > 0)
            await retry.ArrivedAsync(arrived, ct).ConfigureAwait(false);

        logger.LogInformation(
            "Player {PlayerId} uploaded the asset bundle {Kind} {Name} ({Hash})",
            player,
            kind,
            name,
            hash
        );

        return await SnapshotAsync(dbCtx, row, ct).ConfigureAwait(false);
    }

    public Task<ImmutableArray<AssetCheckSnapshot>> GetChecksAsync(CancellationToken ct) =>
        checks.RunAsync(ct);

    public Task<ImmutableArray<AssetCheckFinding>> GetCheckFindingsAsync(CancellationToken ct) =>
        checks.FindingsAsync(ct);

    /// <summary>
    /// The asset type a library of this kind converts as: clothing as <c>figure</c>, effects as
    /// <c>fx</c>, furniture and pets as they are.
    /// </summary>
    public static string? AssetTypeOf(AssetBundleKind kind) =>
        kind switch
        {
            AssetBundleKind.Figure => AssetDataFilter.FIGURE,
            AssetBundleKind.Effect => AssetDataFilter.EFFECT,
            _ => null,
        };

    /// <summary>
    /// The upload as the bundle to keep: a library converted, a <c>.nitro</c> as it is once it
    /// reads, one of the old layout repacked as the current one.
    /// </summary>
    private static byte[] ToBundle(AssetBundleKind kind, string name, string extension, byte[] data)
    {
        try
        {
            if (extension == AssetBundleStore.EXTENSION && !LegacyNitroBundle.IsLegacy(data))
            {
                NitroBundle.Read(data);

                return data;
            }

            return NitroConverter.Convert(data, name, AssetTypeOf(kind)).Write();
        }
        catch (AssetFormatException ex)
        {
            throw new ArgumentException($"The file can't be taken: {ex.Message}", ex);
        }
    }

    private static IQueryable<AssetBundleEntity> Filter(
        TurboDbContext dbCtx,
        AssetBundleKind? kind,
        string? query,
        AssetBundleStatusFilter status
    )
    {
        var rows = dbCtx.AssetBundles.AsNoTracking();

        if (kind is { } only)
            rows = rows.Where(x => x.Kind == only);

        var text = query?.Trim();

        if (!string.IsNullOrEmpty(text))
        {
            if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            {
                // A number finds the effect or pet type it is, as well as a name it is part of.
                rows = rows.Where(x =>
                    x.Name.Contains(text)
                    || (
                        x.Kind == AssetBundleKind.Effect
                        && dbCtx.AvatarEffects.Any(e => e.Id == id && e.Library == x.Name)
                    )
                    || (
                        x.Kind == AssetBundleKind.Pet
                        && dbCtx.PetTypes.Any(p => p.Id == id && p.Library == x.Name)
                    )
                );
            }
            else
            {
                rows = rows.Where(x => x.Name.Contains(text));
            }
        }

        return status switch
        {
            AssetBundleStatusFilter.Ok => rows.Where(x => x.Hash != null && x.Error == null),
            AssetBundleStatusFilter.Failed => rows.Where(x => x.Error != null),
            _ => rows,
        };
    }

    private static Task<AssetBundleEntity?> FindAsync(
        IQueryable<AssetBundleEntity> rows,
        AssetBundleKind kind,
        string name,
        CancellationToken ct
    ) => rows.FirstOrDefaultAsync(x => x.Kind == kind && x.Name == name, ct);

    /// <summary>One bundle as the panel shows it, asked of just what it needs.</summary>
    private static async Task<AssetBundleSnapshot> SnapshotAsync(
        TurboDbContext dbCtx,
        AssetBundleEntity row,
        CancellationToken ct
    )
    {
        var numbers = (
            await AssetBundleNumbers
                .LoadAsync(dbCtx, row.Kind, ct, [row.Name])
                .ConfigureAwait(false)
        ).Of(row.Kind, row.Name);

        return row.ToSnapshot(
            await IsUsedAsync(dbCtx, row, numbers, ct).ConfigureAwait(false),
            numbers
        );
    }

    /// <summary>Whether the hotel names this one bundle, a pet's by the types it is.</summary>
    private static async Task<bool> IsUsedAsync(
        TurboDbContext dbCtx,
        AssetBundleEntity row,
        ImmutableArray<int> numbers,
        CancellationToken ct
    )
    {
        switch (row.Kind)
        {
            case AssetBundleKind.Furniture:
                foreach (var className in FurnitureAssetNames.ClassNamesOf(row.Name))
                {
                    var colours = $"{className}*";

                    if (
                        await dbCtx
                            .FurnitureDefinitions.AsNoTracking()
                            .AnyAsync(x => x.Name == className || x.Name.StartsWith(colours), ct)
                            .ConfigureAwait(false)
                    )
                        return true;
                }

                return false;
            case AssetBundleKind.Pet:
                var types = numbers.ToList();

                return types.Count > 0
                    && await dbCtx
                        .PetBreeds.AsNoTracking()
                        .AnyAsync(x => types.Contains(x.TypeId), ct)
                        .ConfigureAwait(false);
            default:
                return true;
        }
    }

    /// <summary>What a bundle's zip holds; nothing when its file is gone or unreadable.</summary>
    private ImmutableArray<AssetBundleEntry> FilesOf(AssetBundleKind kind, string name)
    {
        var path = store.FullPathOf(kind, name);

        // An image or a sound is one file, not a zip of them.
        if (!kind.IsBundle() || !File.Exists(path))
            return [];

        try
        {
            using var zip = ZipFile.OpenRead(path);

            return
            [
                .. zip
                    .Entries.Where(x => !x.FullName.EndsWith('/'))
                    .Select(x => new AssetBundleEntry { Name = x.FullName, Size = x.Length }),
            ];
        }
        catch (InvalidDataException ex)
        {
            logger.LogWarning(
                ex,
                "The asset bundle {Kind} {Name} is not a readable zip",
                kind,
                name
            );

            return [];
        }
    }
}
