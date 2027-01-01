using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Media;
using Turbo.Database.Context;
using Turbo.Database.Entities.Assets;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Players;

namespace Turbo.Admin.Catalog;

/// <summary>
/// The catalog's pictures - the headers and teasers its pages show - as the files in
/// <c>c_images/catalogue</c> (<c>docs/asset-bundles.md</c>), however they got there, each with the
/// pages that show it. The folder is the client's image library's, so the front page's promos and
/// the wallpapers' pictures are there too, with what shows those. The Images tab and a page's
/// picture picker both list them from here. An upload is a GIF or a PNG, written into the folder as
/// <c>&lt;name&gt;.gif</c>, the file the client asks for, and recorded so a publish sends it;
/// players see it once the assets are published.
/// </summary>
public sealed class AdminCatalogImages(
    IDbContextFactory<TurboDbContext> database,
    IAssetBundleStore store,
    TimeProvider time,
    ILogger<AdminCatalogImages> logger,
    MediaLibrary? media = null
)
{
    /// <summary>The most pictures a page of the list holds: enough for the picker to take them all.</summary>
    public const int PAGE_SIZE_MAX = 5000;

    /// <summary>The largest picture an upload may be.</summary>
    public const int UPLOAD_MAX_BYTES = 4 * 1024 * 1024;

    /// <summary>Every picture.</summary>
    public const string SHOW_ALL = "all";

    /// <summary>Pictures nothing shows, a page or anything else.</summary>
    public const string SHOW_UNUSED = "unused";

    private const string GIF = ".gif";
    private const string PNG = ".png";

    private const AssetBundleKind KIND = AssetBundleKind.CatalogImage;

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    /// The file a page's picture is loaded from: the name with <c>.gif</c> after it, as the client's
    /// <c>asset.urls.catalog</c> asks, unless it already names a GIF or PNG.
    /// </summary>
    public static string FileOf(string name)
    {
        var trimmed = name.Trim();

        return IsPictureFile(trimmed) ? trimmed : trimmed + GIF;
    }

    /// <summary>The name a page gives for a file: without its <c>.gif</c>.</summary>
    public static string NameOf(string file) =>
        file.EndsWith(GIF, StringComparison.OrdinalIgnoreCase) ? file[..^GIF.Length] : file;

    /// <summary>
    /// A page (from 0) of the pictures in the folder whose name holds <paramref name="query"/>, of
    /// those <paramref name="show"/> picks, by name; null when <paramref name="show"/> is neither.
    /// </summary>
    public async Task<CatalogImagesResponse?> ListAsync(
        string? query,
        string? show,
        int page,
        int size,
        CancellationToken ct
    )
    {
        show = string.IsNullOrWhiteSpace(show) ? SHOW_ALL : show.Trim().ToLowerInvariant();

        if (show is not (SHOW_ALL or SHOW_UNUSED))
            return null;

        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var usage = await UsageAsync(db, ct).ConfigureAwait(false);
        var elsewhere = await ElsewhereAsync(ct).ConfigureAwait(false);
        var words = query?.Trim() ?? string.Empty;
        var matches = store
            .NamesOnDisk(KIND)
            .Where(file => IsPictureFile(file) && store.IsValidName(KIND, file))
            .Where(file =>
                words.Length == 0
                || NameOf(file).Contains(words, StringComparison.OrdinalIgnoreCase)
            )
            .Select(file => ItemOf(file, usage, elsewhere))
            .Where(x => show != SHOW_UNUSED || x is { Pages: [], Elsewhere: [] })
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        size = Math.Clamp(size, 1, PAGE_SIZE_MAX);

        return new CatalogImagesResponse(
            matches.Count,
            [.. matches.Skip(Math.Max(0, page) * size).Take(size)]
        );
    }

    /// <summary>
    /// The pictures pages show that the folder does not have, so no publish sends them and
    /// players see none: each with the pages that show it, by name.
    /// </summary>
    public async Task<IReadOnlyList<CatalogImageItem>> MissingAsync(CancellationToken ct)
    {
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var usage = await UsageAsync(db, ct).ConfigureAwait(false);
        var onDisk = store.NamesOnDisk(KIND);

        return
        [
            .. usage
                .Where(x => !onDisk.Contains(x.Key))
                .Select(x => new CatalogImageItem(NameOf(x.Key), x.Key, 0, null, x.Value, []))
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>A picture's file on this server; null when it has none.</summary>
    public string? FilePathOf(string name)
    {
        var file = FileOf(name);

        if (!store.IsValidName(KIND, file))
            return null;

        var path = store.FullPathOf(KIND, file);

        return File.Exists(path) ? path : null;
    }

    /// <summary>A picture's content type, by its first bytes: PNG or GIF.</summary>
    public static string ContentTypeOf(ReadOnlySpan<byte> head) =>
        head.StartsWith(PngSignature) ? "image/png" : "image/gif";

    /// <summary>
    /// Writes an uploaded GIF or PNG into the folder as the picture <paramref name="name"/> (the
    /// file's name when none is given), replacing one of the name. Throws
    /// <see cref="ArgumentException"/>, with why, for a name, file or size it can't take.
    /// </summary>
    public async Task<CatalogImageItem> UploadAsync(
        string? name,
        string fileName,
        byte[] data,
        PlayerId player,
        CancellationToken ct
    )
    {
        var file = Checked(name, fileName, data);
        var hash = await store.WriteAsync(KIND, file, data, ct).ConfigureAwait(false);

        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        // What a publish sends: the files recorded with their hash.
        var row = await db
            .AssetBundles.FirstOrDefaultAsync(x => x.Kind == KIND && x.Name == file, ct)
            .ConfigureAwait(false);

        if (row is null)
        {
            row = new AssetBundleEntity
            {
                Kind = KIND,
                Name = file,
                Source = AssetBundleSource.Upload,
            };
            db.AssetBundles.Add(row);
        }

        row.Source = AssetBundleSource.Upload;
        row.Revision = null;
        row.Hash = hash;
        row.Size = data.LongLength;
        row.Error = null;
        row.Retry = false;
        row.UpdatedAt = time.GetUtcNow().UtcDateTime;

        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        logger.LogInformation(
            "Player {PlayerId} uploaded the catalog picture {File} ({Hash})",
            player,
            file,
            hash
        );

        return ItemOf(
            file,
            await UsageAsync(db, ct).ConfigureAwait(false),
            await ElsewhereAsync(ct).ConfigureAwait(false)
        );
    }

    /// <summary>
    /// Why <paramref name="data"/> can't be the picture <paramref name="name"/>, as
    /// <see cref="UploadAsync"/> would refuse it; null when it can. Nothing is written.
    /// </summary>
    public string? ProblemOf(string name, byte[] data)
    {
        try
        {
            Checked(name, FileOf(name), data);

            return null;
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>
    /// The pictures a plugin's content may hold, as the hotel records them: those of one of
    /// <paramref name="names"/> or numbered one of <paramref name="ids"/>, and, when both are
    /// null, the hotel's own: every one staff uploaded. Habbo's come with Habbo's releases.
    /// </summary>
    internal async Task<List<AssetBundleEntity>> HeldAsync(
        IReadOnlyCollection<string>? names,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    )
    {
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var query = db.AssetBundles.AsNoTracking().Where(x => x.Kind == KIND);

        if (names is null && ids is null)
            return await query
                .Where(x => x.Source == AssetBundleSource.Upload && x.Hash != null)
                .OrderBy(x => x.Name)
                .ToListAsync(ct)
                .ConfigureAwait(false);

        var files = (names ?? []).Select(FileOf).ToHashSet(StringComparer.Ordinal);
        var numbered = (ids ?? []).ToHashSet();

        return
        [
            .. (
                await query
                    .Where(x => files.Contains(x.Name) || numbered.Contains(x.Id))
                    .OrderBy(x => x.Id)
                    .ToListAsync(ct)
                    .ConfigureAwait(false)
            )
            // The database's collation folds case; a file's name is told apart exactly.
            .Where(x => numbered.Contains(x.Id) || files.Contains(x.Name)),
        ];
    }

    /// <summary>
    /// The files a page shows, once the pages numbered <paramref name="leaving"/> are gone: what
    /// a picture can't be taken away from under.
    /// </summary>
    internal async Task<IReadOnlySet<string>> ShownAsync(
        IReadOnlyCollection<int> leaving,
        CancellationToken ct
    )
    {
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return (await UsageAsync(db, ct).ConfigureAwait(false))
            .Where(x => x.Value.Any(page => !leaving.Contains(page.Id)))
            .Select(x => x.Key)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Deletes a picture's file, and its record when it has one; false when it had neither.</summary>
    public async Task<bool> DeleteAsync(string name, PlayerId player, CancellationToken ct)
    {
        var file = FileOf(name);

        if (!store.IsValidName(KIND, file))
            return false;

        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var row = await db
            .AssetBundles.FirstOrDefaultAsync(x => x.Kind == KIND && x.Name == file, ct)
            .ConfigureAwait(false);
        var hadFile = File.Exists(store.FullPathOf(KIND, file));

        if (row is null && !hadFile)
            return false;

        store.Delete(KIND, file);

        if (row is not null)
        {
            db.AssetBundles.Remove(row);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        logger.LogInformation("Player {PlayerId} deleted the catalog picture {File}", player, file);

        return true;
    }

    /// <summary>
    /// The file an upload is written as: <paramref name="name"/>, or the file's own when none
    /// is given, with <c>.gif</c> after it. Throws <see cref="ArgumentException"/>, with why,
    /// for a name, file or size that can't be taken.
    /// </summary>
    private string Checked(string? name, string fileName, byte[] data)
    {
        if (data.Length == 0)
            throw new ArgumentException("The file is empty.");

        if (data.Length > UPLOAD_MAX_BYTES)
            throw new ArgumentException(
                $"A picture is at most {UPLOAD_MAX_BYTES / (1024 * 1024)} MB."
            );

        if (!IsGif(data) && !data.AsSpan().StartsWith(PngSignature))
            throw new ArgumentException($"{fileName} is not a GIF or a PNG.");

        var given = string.IsNullOrWhiteSpace(name)
            ? Path.GetFileNameWithoutExtension(fileName)
            : name.Trim();

        // The client asks for <name>.gif, so that is the file, whichever the picture is.
        if (IsPictureFile(given))
            given = given[..^GIF.Length];

        var file = given + GIF;

        if (given.Length == 0 || !store.IsValidName(KIND, file))
            throw new ArgumentException(
                $"\"{given}\" can't be a picture's name: letters, digits, _ - and . only."
            );

        return file;
    }

    private static bool IsGif(ReadOnlySpan<byte> data) =>
        data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8);

    private static bool IsPictureFile(string file) =>
        file.EndsWith(GIF, StringComparison.OrdinalIgnoreCase)
        || file.EndsWith(PNG, StringComparison.OrdinalIgnoreCase);

    private async Task<IReadOnlyDictionary<string, string[]>> ElsewhereAsync(
        CancellationToken ct
    ) =>
        media is null
            ? new Dictionary<string, string[]>()
            : await media.CatalogPicturesElsewhereAsync(ct).ConfigureAwait(false);

    /// <summary>A file in the folder, as the file says, with the pages that show it and what else does.</summary>
    private CatalogImageItem ItemOf(
        string file,
        IReadOnlyDictionary<string, CatalogImagePage[]> usage,
        IReadOnlyDictionary<string, string[]> elsewhere
    )
    {
        var info = new FileInfo(store.FullPathOf(KIND, file));

        return new(
            NameOf(file),
            file,
            info.Exists ? info.Length : 0,
            info.Exists ? info.LastWriteTimeUtc : null,
            usage.TryGetValue(file, out var pages) ? pages : [],
            elsewhere.TryGetValue(file, out var titles) ? titles : []
        );
    }

    /// <summary>The pages that show each picture, by its file.</summary>
    private async Task<Dictionary<string, CatalogImagePage[]>> UsageAsync(
        TurboDbContext db,
        CancellationToken ct
    )
    {
        var pages = await db
            .CatalogPages.AsNoTracking()
            .Where(x => x.ImageData != null)
            .Select(x => new
            {
                x.Id,
                x.Localization,
                x.ImageData,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return pages
            .SelectMany(page =>
                (page.ImageData ?? [])
                    .Select(x => x.Trim())
                    .Where(x => x.Length > 0 && store.IsValidName(KIND, FileOf(x)))
                    .Select(FileOf)
                    .Distinct(StringComparer.Ordinal)
                    .Select(file =>
                        (File: file, Page: new CatalogImagePage(page.Id, page.Localization))
                    )
            )
            .GroupBy(x => x.File, StringComparer.Ordinal)
            .ToDictionary(
                x => x.Key,
                x =>
                    x.Select(y => y.Page)
                        .OrderBy(y => y.Title, StringComparer.OrdinalIgnoreCase)
                        .ToArray(),
                StringComparer.Ordinal
            );
    }
}
