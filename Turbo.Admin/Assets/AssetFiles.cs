using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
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
