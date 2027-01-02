using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Admin.Content.Sections;
using Turbo.Admin.Media;
using Turbo.Database.Context;
using Turbo.Database.Entities.Assets;
using Turbo.Database.Extensions;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players;

namespace Turbo.Admin.Assets;

/// <summary>
/// The files of the asset folder that are no <c>.nitro</c> bundle (<c>docs/asset-bundles.md</c>):
/// everything in the client's image library (<c>c_images</c>: the badges, the catalog's pictures
/// and icons, and any other picture) and its sounds. Which file may be kept under a name, and
/// keeping it, is the same whether a pack brings it or staff import it: it is recorded as
/// uploaded, so a publish sends it and a sync leaves it alone.
/// </summary>
public sealed partial class AssetFiles(
    IDbContextFactory<TurboDbContext> database,
    IAssetBundleStore store,
    TimeProvider time,
    ILogger<AssetFiles> logger,
    MediaLibrary? media = null,
    IPackRetry? retry = null
)
{
    /// <summary>The largest file one may be.</summary>
    public const int MAX_BYTES = MediaLibrary.UPLOAD_MAX_BYTES;

    /// <summary>The sounds' folder in the asset folder.</summary>
    private const string SOUNDS = SoundContentSection.NAME + "/";

    /// <summary>The side a picture is at most to be taken for a badge: the client draws one at 40, and a few of Habbo's are larger.</summary>
    private const int BADGE_SIDE = 50;

    private const string NO_FOLDER =
        "A picture's path starts with c_images/ and a sound's with sounds/.";

    private const string GIF = ".gif";
    private const string JSON = ".json";

    /// <summary>
    /// Why <paramref name="data"/> can't be kept as the file <paramref name="name"/> of
    /// <paramref name="kind"/>; null when it can. A badge and a catalog picture are asked for as
    /// <c>.gif</c> whether they are a GIF or a PNG; every other image is of its name's type.
    /// </summary>
    public string? ProblemOf(AssetBundleKind kind, string name, byte[] data)
    {
        if (!store.IsValidName(kind, name))
            return $"\"{name}\" can't be a file's name: letters, digits, _ - and . only.";

        if (kind == AssetBundleKind.Badge && CanadianBadges.IsPicture(name))
            return "The hotel keeps no Canadian (_HHCA) badges.";

        if (data.Length == 0)
            return "The file is empty.";

        if (data.Length > MAX_BYTES)
            return string.Create(
                CultureInfo.InvariantCulture,
                $"A file is at most {MAX_BYTES / (1024 * 1024)} MB."
            );

        return kind switch
        {
            AssetBundleKind.Sound => SoundProblem(name, data),
            AssetBundleKind.Badge
            or AssetBundleKind.CatalogImage
                when name.EndsWith(GIF, StringComparison.OrdinalIgnoreCase) =>
                MediaImageSize.TypeOf(data) is "gif" or "png"
                    ? null
                    : $"{name} is not a GIF or a PNG.",
            // The Habbicons' list is beside the sheets it cuts them from.
            AssetBundleKind.LibraryImage
                when name.StartsWith(ImageLibraryPaths.HABBICONS, StringComparison.Ordinal)
                    && name.EndsWith(JSON, StringComparison.OrdinalIgnoreCase) => IsJson(data)
                ? null
                : $"{name} is not JSON.",
            _ => MediaLibrary.Problem(Path.GetFileName(name), data),
        };
    }

    /// <summary>
    /// Keeps the file over the one of its name, when there is one; its row. What of a pack waited
    /// for it (an achievement for its badge's picture) is given. Throws
    /// <see cref="ArgumentException"/>, with why, for one <see cref="ProblemOf"/> finds fault with.
    /// </summary>
    public async Task<AssetBundleEntity> KeepAsync(
        AssetBundleKind kind,
        string name,
        byte[] data,
        PlayerId player,
        CancellationToken ct
    )
    {
        if (ProblemOf(kind, name, data) is { } problem)
            throw new ArgumentException(problem);

        var hash = await store.WriteAsync(kind, name, data, ct).ConfigureAwait(false);
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);
        var row = await db.KeepUploadAsync(
                kind,
                name,
                hash,
                data.LongLength,
                time.GetUtcNow().UtcDateTime,
                ct
            )
            .ConfigureAwait(false);

        media?.Changed();

        logger.LogInformation(
            "Player {PlayerId} uploaded the file {Path} ({Hash})",
            player,
            store.PathOf(kind, name),
            hash
        );

        if (retry is not null && BadgeOf(kind, name) is { } code)
            await retry.ArrivedAsync([ContentNames.BadgePicture(code)], ct).ConfigureAwait(false);

        return row;
    }

    /// <summary>
    /// What a picture or a sound would be kept as at <paramref name="path"/> of the asset folder -
    /// or, when none is given, at the path that suits it (<see cref="PathOfAsync"/>) - with nothing
    /// kept; null for a file that is neither.
    /// </summary>
    public async Task<AssetFilePlacing?> PlaceAsync(
        string? path,
        string fileName,
        byte[] data,
        CancellationToken ct
    )
    {
        var type = MediaImageSize.TypeOf(data);

        if (type is null && !IsMp3(data))
            return null;

        path = string.IsNullOrWhiteSpace(path)
            ? await PathOfAsync(Path.GetFileName(fileName.Replace('\\', '/')), type, data, ct)
                .ConfigureAwait(false)
            : path.Trim();

        var size = MediaImageSize.SizeOf(data);
        var owner = path is null ? null : OwnerOf(path);
        var row = owner is { } at
            ? (await HeldAsync([at.Kind], [at], null, ct).ConfigureAwait(false)).FirstOrDefault()
            : null;

        return new AssetFilePlacing(
            path,
            type is not null,
            size?.Width,
            size?.Height,
            row?.Hash is not null,
            row?.Hash is { } hash && hash == store.HashOf(data),
            row?.Source == AssetBundleSource.Habbo,
            path is null ? null
                : owner is { } kept ? ProblemOf(kept.Kind, kept.Name, data)
                : NO_FOLDER
        );
    }

    /// <summary>
    /// Keeps a picture or a sound at a path of the asset folder (<see cref="KeepAsync"/>). Throws
    /// <see cref="ArgumentException"/>, with why, for a path or a file that won't do, and for one of
    /// Habbo's unless <paramref name="replaceHabbo"/> says that Habbo's is to go.
    /// </summary>
    public async Task KeepAtAsync(
        string path,
        byte[] data,
        bool replaceHabbo,
        PlayerId player,
        CancellationToken ct
    )
    {
        var (kind, name) = OwnerOf(path) ?? throw new ArgumentException(NO_FOLDER);
        var held = await HeldAsync([kind], [(kind, name)], null, ct).ConfigureAwait(false);

        if (!replaceHabbo && held.Exists(x => x.Source == AssetBundleSource.Habbo))
            throw new ArgumentException(
                $"{path} is a file of Habbo's: give this one another name, or say that Habbo's is to be replaced."
            );

        await KeepAsync(kind, name, data, player, ct).ConfigureAwait(false);
    }

    /// <summary>The kind that keeps the file at a path of the asset folder, and its name there; null outside its pictures and sounds.</summary>
    public static (AssetBundleKind Kind, string Name)? OwnerOf(string path) =>
        path.StartsWith(ImageLibraryPaths.ROOT, StringComparison.Ordinal)
            ? ImageLibraryPaths.OwnerOf(path[ImageLibraryPaths.ROOT.Length..])
        : path.StartsWith(SOUNDS, StringComparison.Ordinal)
            ? (AssetBundleKind.Sound, path[SOUNDS.Length..])
        : null;

    /// <summary>
    /// Where a file goes by itself: a sound with the sounds, a catalog icon by its name, a picture
    /// over the one picture the hotel has of its name, and any other as small as a badge with the
    /// badges. Null when nothing says, which is for staff to.
    /// </summary>
    private async Task<string?> PathOfAsync(
        string file,
        string? type,
        byte[] data,
        CancellationToken ct
    )
    {
        if (type is null)
            return SOUNDS + file;

        if (ImageLibraryPaths.IsCatalogIcon(file))
            return ImageLibraryPaths.ROOT + ImageLibraryPaths.CATALOGUE + file;

        // The client asks for a badge and a catalog picture as .gif, also when it is a PNG.
        var asked = type is "gif" or "png" ? Path.ChangeExtension(file, GIF) : file;
        string[] names = [.. new[] { file, asked }.Distinct(StringComparer.Ordinal)];
        string[] ends = [.. names.Select(x => "/" + x)];
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);
        var held = await db
            .AssetBundles.AsNoTracking()
            .Where(x =>
                ImageLibraryPaths.KINDS.Contains(x.Kind)
                && (
                    x.Name == names[0]
                    || x.Name == names[names.Length - 1]
                    || x.Name.EndsWith(ends[0])
                    || x.Name.EndsWith(ends[ends.Length - 1])
                )
            )
            .Select(x => new { x.Kind, x.Name })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var mine = held.Where(x => names.Contains(x.Name.Split('/')[^1])).ToList();

        return mine.Count == 1 ? store.PathOf(mine[0].Kind, mine[0].Name)
            : mine.Count == 0
            && type is "gif" or "png"
            && MediaImageSize.SizeOf(data) is { Width: <= BADGE_SIDE, Height: <= BADGE_SIDE }
                ? ImageLibraryPaths.ROOT + ImageLibraryPaths.BADGES + asked
            : null;
    }

    /// <summary>The files of these kinds a pack may hold (<see cref="AssetBundleEntityExtensions.HeldAsync"/>).</summary>
    internal async Task<List<AssetBundleEntity>> HeldAsync(
        IReadOnlyCollection<AssetBundleKind> kinds,
        IReadOnlyCollection<(AssetBundleKind Kind, string Name)>? named,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    )
    {
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db.HeldAsync(kinds, named, ids, ct).ConfigureAwait(false);
    }

    /// <summary>The code of the badge a file is the picture of; null for any other file.</summary>
    internal static string? BadgeOf(AssetBundleKind kind, string name) =>
        kind == AssetBundleKind.Badge ? Path.GetFileNameWithoutExtension(name) : null;

    /// <summary>Why a file can't be a sound the client asks for, one of its trax samples; null when it can.</summary>
    private static string? SoundProblem(string name, byte[] data) =>
        !SampleName().IsMatch(name)
            ? $"{name} is no sound the client asks for: name it sound_machine_sample_<number>.mp3."
        : IsMp3(data) ? null
        : $"{name} is not an MP3.";

    /// <summary>Whether the bytes start as an MP3 does: with its tag, or with its first frame.</summary>
    private static bool IsMp3(ReadOnlySpan<byte> data) =>
        data.StartsWith("ID3"u8)
        || (data.Length > 1 && data[0] == 0xFF && (data[1] & 0xE0) == 0xE0);

    private static bool IsJson(byte[] data)
    {
        try
        {
            using var _ = JsonDocument.Parse(data);

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    [GeneratedRegex("^sound_machine_sample_[0-9]+\\.mp3$", RegexOptions.CultureInvariant)]
    private static partial Regex SampleName();
}
