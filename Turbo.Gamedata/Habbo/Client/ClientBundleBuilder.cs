using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Assets;
using Turbo.Assets.Conversion;
using Turbo.Assets.Hab;
using Turbo.Assets.Nitro;
using Turbo.Database.Context;
using Turbo.Database.Entities.Assets;
using Turbo.Gamedata.Assets.Publishing;
using Turbo.Gamedata.Effects;
using Turbo.Gamedata.Figures;
using Turbo.Gamedata.HandItems;
using Turbo.Habbo.Client;
using Turbo.Habbo.Client.Theme;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;

namespace Turbo.Gamedata.Habbo.Client;

/// <summary>
/// The client libraries nitro-studio builds from a release of Habbo's HTML client rather than
/// converting them, built here from the release the hotel follows and kept in the bundle store as
/// templates:
/// <list type="bullet">
/// <item><c>habbo-avatar-render-lib</c> (<c>server/avatar-data.ts</c>): the avatar additions (the
/// typing and muted bubbles, the idle Zs, the numbers) on one sheet under the names the renderer asks
/// for them by, and the tables it starts from - geometry, part sets, the placeholder figure, the
/// built-in animations, the action offsets and the animations - converted from the library's XML;</item>
/// <item><c>habbo-room-object-visualization-lib</c> (<c>server/renderer-assets.ts</c>): its bitmaps,
/// the Variable FX's above all, on one sheet, with <c>variable-fx-tables.json</c> - each icon's offset and the renderer
/// each id draws with.</item>
/// <item><c>habbo-localization-com</c>: the client's embedded texts, a
/// <c>DefaultLocalizations_&lt;lang&gt;.json</c> per language;</item>
/// <item><c>habbo-sound-manager-flash10-com</c>: the client's own sounds, an mp3 each;</item>
/// <item>a window template bundle for every other library of the client's with a layout or a bitmap,
/// the UI theme in the window manager's (<see cref="ClientTemplates"/>, <see cref="ClientTheme"/>).</item>
/// </list>
/// A bundle is stamped with the library's hash, so a release that leaves a library as it was builds
/// nothing again; one the hotel uploaded itself is left alone. The window templates are the
/// exception: once the hotel has them, a release that changed them only lists what it changed
/// (<see cref="PreviewTemplatesAsync"/>), and they are built from it when staff take them in. Then
/// the chat styles follow the release (<see cref="IChatStyleService.FollowClientAsync"/>). What the
/// last build read, left out and could not pack is kept beside the releases
/// (<c>.habbo-client/build.json</c>).
/// </summary>
internal sealed class ClientBundleBuilder(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IAssetBundleStore store,
    HabboClientService client,
    IChatStyleService chatStyles,
    TimeProvider time,
    ILogger<ClientBundleBuilder> logger
) : IHabboClientBuilds
{
    private const string BUILD_FILE = "build.json";

    /// <summary>Changed when a bundle is built differently, so every one is built again.</summary>
    private const string BUILD = "2";

    /// <summary>A template bundle's revision: this, its build, and the hash of the release's libraries.</summary>
    private const string TEMPLATES_PREFIX = "templates:";

    /// <summary>Changed when the templates are packed differently, so every one is built again.</summary>
    private const string TEMPLATES_BUILD = "3";

    /// <summary>The stamp of an avatar render bundle built without Habbo's avatar actions.</summary>
    private const string NO_ACTIONS = "no-actions";

    /// <summary>The side of a comparison that has no bundle: a library added, or gone from the release.</summary>
    private static readonly IReadOnlyDictionary<string, byte[]> NO_FILES = ImmutableDictionary<
        string,
        byte[]
    >.Empty;

    /// <summary>
    /// Builds every bundle whose library changed in the followed release - with
    /// <paramref name="force"/>, every one, and the chat styles' bundle - then lets the chat styles
    /// follow it; how many bundles were built. Window templates Habbo changed since the hotel's
    /// were built are built only with <paramref name="takeTemplates"/>: without it they stay as
    /// they are, forced or not, and wait to be taken in. <paramref name="avatarActions"/> is Habbo's <c>HabboAvatarActions.xml</c>, which
    /// the avatar render library's bundle carries as <c>actions.json</c>; without it (Habbo could not
    /// be asked) a bundle built with it before is kept, as the avatars would only stand without one.
    /// </summary>
    public async Task<int> BuildAsync(
        byte[]? avatarActions,
        PlayerId player,
        bool force,
        bool takeTemplates,
        Action<string> log,
        CancellationToken ct
    )
    {
        var notes = new List<string>();

        void Note(string message)
        {
            notes.Add(message);
            log(message);
        }

        var release = await client.OpenFollowedAsync(ct).ConfigureAwait(false);

        if (release is null)
        {
            log(
                "No release of Habbo's HTML client is downloaded: the client's own libraries are not built."
            );

            return 0;
        }

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);
        var built = 0;

        // The actions table names effects, and the parts hand items are drawn from, by Habbo's
        // numbers; it is written in the hotel's.
        var movedEffects = await HabboEffectNumbers.MovedAsync(dbCtx, ct).ConfigureAwait(false);
        var movedCarried = await FigurePartBook
            .MovedAsync(dbCtx, HandItemCatalog.CARRIED_PART, ct)
            .ConfigureAwait(false);
        var actions = avatarActions is null ? null : Encoding.UTF8.GetString(avatarActions);
        var actionsStamp = avatarActions is null
            ? NO_ACTIONS
            : Convert.ToHexStringLower(SHA256.HashData(avatarActions))[..16]
                + MovedStamp(movedEffects, movedCarried);
        var builds = new (
            string Library,
            string Stamp,
            Func<HabLibrary, Dictionary<string, byte[]>> Build
        )[]
        {
            (ClientLibraries.AVATAR, actionsStamp, hab =>
                ClientLibraries.AvatarRender(hab, actions, movedEffects, movedCarried)
            ),
            (ClientLibraries.VISUALIZATION, string.Empty, ClientLibraries.Visualization),
            (ClientLibraries.LOCALIZATION, string.Empty, ClientLibraries.Localization),
            (ClientLibraries.SOUNDS, string.Empty, ClientLibraries.Sounds),
        };

        foreach (var (library, stamp, build) in builds)
        {
            var path = $"generated/{library}.hab";
            var row = await dbCtx
                .AssetBundles.FirstOrDefaultAsync(
                    x => x.Kind == AssetBundleKind.Template && x.Name == library,
                    ct
                )
                .ConfigureAwait(false);

            if (row?.Source == AssetBundleSource.Upload)
            {
                Note($"{library} is the hotel's own upload: left as it is.");

                continue;
            }

            if (
                !release.FileHashes.TryGetValue(path, out var sha256)
                || release.Read(path) is not { } data
            )
            {
                Note($"Habbo's HTML client {release.Version} has no {path}.");

                continue;
            }

            // Half the library's hash, as the templates have it: the revision column holds 64.
            var revision =
                $"client:{BUILD}:{sha256[..Math.Min(sha256.Length, 32)]}{(stamp.Length > 0 ? ":" + stamp : "")}";

            if (!force && row?.Revision == revision && row.Error is null)
                continue;

            if (
                stamp == NO_ACTIONS
                && row?.Source == AssetBundleSource.Built
                && row.Revision?.EndsWith(":" + NO_ACTIONS, StringComparison.Ordinal) == false
            )
            {
                Note($"{library} kept as it is: Habbo's avatar actions could not be read.");

                continue;
            }

            Dictionary<string, byte[]> files;

            try
            {
                files = build(HabLibrary.Read(data, library));
            }
            catch (Exception ex) when (ex is AssetFormatException or FormatException)
            {
                logger.LogWarning(
                    ex,
                    "{Library} could not be built from Habbo's HTML client {Version}",
                    library,
                    release.Version
                );
                Note(
                    $"{library} could not be built from Habbo's HTML client {release.Version}: {ex.Message}"
                );

                continue;
            }

            await SaveAsync(dbCtx, row, library, files, revision, release.Version, ct)
                .ConfigureAwait(false);
            built++;
            log($"Built {library} from Habbo's HTML client {release.Version}.");
        }

        var templates = await TemplatesAsync(dbCtx, release, force, takeTemplates, log, Note, ct)
            .ConfigureAwait(false);

        built += templates?.Built ?? 0;

        var chatBuilt = false;

        try
        {
            if (await chatStyles.FollowClientAsync(player, ct).ConfigureAwait(false) is { } taken)
            {
                // Taking a style in builds the chat bundle by itself.
                chatBuilt = taken.Added + taken.Updated > 0;
                log(
                    $"Chat styles taken from Habbo's HTML client {release.Version}: {taken.Added} added, {taken.Updated} updated, {taken.Kept} kept as the hotel changed them."
                );
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            Note($"The chat styles could not be taken from the client: {ex.Message}");
        }

        if (force && !chatBuilt)
        {
            try
            {
                if (await chatStyles.RebuildAsync(ct).ConfigureAwait(false))
                {
                    built++;
                    log($"Built {ClientLibraries.CHAT} from the hotel's chat styles.");
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or FormatException)
            {
                logger.LogWarning(ex, "The chat styles' bundle could not be built");
                Note($"{ClientLibraries.CHAT} could not be built: {ex.Message}");
            }
        }

        if (built > 0 || force)
            await WriteBuildAsync(release.Version, templates, notes, ct).ConfigureAwait(false);

        return built;
    }

    public async Task<HabboClientBuildSnapshot> GetAsync(CancellationToken ct)
    {
        var last = await ReadBuildAsync(ct).ConfigureAwait(false);
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);
        var rows = await dbCtx
            .AssetBundles.AsNoTracking()
            .Where(x => x.Kind == AssetBundleKind.Template)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var names = new HashSet<string>(ReleaseTemplates.OWN_BUILDS, StringComparer.Ordinal);

        names.UnionWith(last?.Templates ?? []);
        names.UnionWith(
            rows.Where(x =>
                    x.Source == AssetBundleSource.Built
                    && x.Revision?.StartsWith(TEMPLATES_PREFIX, StringComparison.Ordinal) == true
                )
                .Select(x => x.Name)
        );

        return new HabboClientBuildSnapshot
        {
            Libraries =
            [
                .. rows.Where(x => names.Contains(x.Name))
                    .OrderBy(x => KindOf(x.Name) == "template")
                    .ThenBy(x => x.Name, StringComparer.Ordinal)
                    .Select(x => new HabboClientBuiltLibrary
                    {
                        Library = x.Name,
                        Kind = KindOf(x.Name),
                        Uploaded = x.Source == AssetBundleSource.Upload,
                        Size = x.Size,
                        UpdatedAt = x.UpdatedAt,
                    }),
            ],
            Version = last?.Version,
            BuiltAt = last?.BuiltAt,
            Problems = [.. last?.Problems ?? []],
            Notes = [.. last?.Notes ?? []],
        };
    }

    private static string KindOf(string library) =>
        library switch
        {
            ClientLibraries.AVATAR => "avatar",
            ClientLibraries.VISUALIZATION => "variable-fx",
            ClientLibraries.LOCALIZATION => "texts",
            ClientLibraries.SOUNDS => "sounds",
            ClientLibraries.CHAT => "chat",
            ClientTemplates.WINDOW_MANAGER => "window-manager",
            _ => "template",
        };

    private string BuildPath => Path.Combine(store.Root, ".habbo-client", BUILD_FILE);

    private async Task<BuildFile?> ReadBuildAsync(CancellationToken ct)
    {
        try
        {
            return File.Exists(BuildPath)
                ? JsonSerializer.Deserialize<BuildFile>(
                    await File.ReadAllTextAsync(BuildPath, ct).ConfigureAwait(false)
                )
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The last build kept: the release, when, what it left out, and the templates' problems - the
    /// ones of the build before when the templates were up to date and not packed again.
    /// </summary>
    private async Task WriteBuildAsync(
        string version,
        TemplatesBuilt? templates,
        List<string> notes,
        CancellationToken ct
    )
    {
        var before = await ReadBuildAsync(ct).ConfigureAwait(false);
        var file = new BuildFile
        {
            Version = version,
            BuiltAt = time.GetUtcNow().UtcDateTime,
            Templates = templates?.Libraries ?? before?.Templates ?? [],
            Problems = templates?.Problems ?? before?.Problems ?? [],
            Notes = notes,
            TemplatesVersion = templates?.Hashes is null ? before?.TemplatesVersion : version,
            TemplateHashes = templates?.Hashes ?? before?.TemplateHashes ?? [],
        };
        var temp = $"{BuildPath}.{Guid.NewGuid():N}.part";

        Directory.CreateDirectory(Path.GetDirectoryName(BuildPath)!);
        await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(file), ct)
            .ConfigureAwait(false);
        File.Move(temp, BuildPath, overwrite: true);
    }

    private sealed record BuildFile
    {
        public string? Version { get; init; }
        public DateTime? BuiltAt { get; init; }
        public List<string> Templates { get; init; } = [];
        public List<string> Problems { get; init; } = [];
        public List<string> Notes { get; init; } = [];

        /// <summary>The release the template bundles were built from.</summary>
        public string? TemplatesVersion { get; init; }

        /// <summary>Each library of that release the templates could come from, by its path, and its hash.</summary>
        public Dictionary<string, string> TemplateHashes { get; init; } = [];
    }

    /// <summary>
    /// The templates packed: how many bundles were written, every library packed, the problems, and
    /// the libraries they were packed from with their hashes - null when nothing was packed.
    /// </summary>
    private sealed record TemplatesBuilt(
        int Built,
        List<string> Libraries,
        List<string> Problems,
        Dictionary<string, string>? Hashes
    );

    /// <summary>The hotel's template bundles built from the client, of every template row.</summary>
    private static List<AssetBundleEntity> BuiltTemplates(IEnumerable<AssetBundleEntity> rows) =>
        [
            .. rows.Where(x =>
                x.Source == AssetBundleSource.Built
                && x.Revision?.StartsWith(TEMPLATES_PREFIX, StringComparison.Ordinal) == true
            ),
        ];

    /// <summary>
    /// What building the templates from <paramref name="release"/> would change of the hotel's:
    /// each library with a bundle whose hash is not the one the templates were built from
    /// (<paramref name="taken"/>; none known makes every one changed), each with something to pack
    /// (<see cref="ClientTemplates.HasContent"/>) and no bundle yet, changed or not, and each bundle
    /// whose library the release lacks. The hotel's own uploads and the libraries not packed as
    /// templates (<see cref="ReleaseTemplates.IsPacked"/>) are nobody's change.
    /// </summary>
    private static List<HabboClientTemplateUpdate> TemplateChanges(
        HabboClientRelease release,
        List<KeyValuePair<string, string>> habs,
        IReadOnlyDictionary<string, AssetBundleEntity> rows,
        IReadOnlyDictionary<string, string> taken
    )
    {
        var changes = new List<HabboClientTemplateUpdate>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (path, sha256) in habs)
        {
            var name = ReleaseTemplates.LibraryOf(path);

            seen.Add(name);

            if (!ReleaseTemplates.IsPacked(path))
                continue;

            var row = rows.GetValueOrDefault(name);

            if (row?.Source == AssetBundleSource.Upload)
                continue;

            if (row is not null)
            {
                if (taken.GetValueOrDefault(path) != sha256)
                    changes.Add(
                        new() { Library = name, Change = HabboClientTemplateChange.Update }
                    );

                continue;
            }

            if (release.Read(path) is not { } data)
                continue;

            try
            {
                if (ClientTemplates.HasContent(HabLibrary.Read(data, name)))
                    changes.Add(new() { Library = name, Change = HabboClientTemplateChange.Add });
            }
            catch (AssetFormatException)
            {
                // Unreadable: a build says so, and packs nothing from it.
            }
        }

        changes.AddRange(
            BuiltTemplates(rows.Values)
                .Where(x => !seen.Contains(x.Name))
                .Select(x => new HabboClientTemplateUpdate
                {
                    Library = x.Name,
                    Change = HabboClientTemplateChange.Remove,
                })
        );

        return [.. changes.OrderBy(x => x.Library, StringComparer.Ordinal)];
    }

    public async Task<HabboClientTemplatesPreview> PreviewTemplatesAsync(CancellationToken ct) =>
        await PreviewAsync(await OpenReleaseAsync(ct).ConfigureAwait(false), ct)
            .ConfigureAwait(false);

    private async Task<HabboClientRelease> OpenReleaseAsync(CancellationToken ct) =>
        await client.OpenFollowedAsync(ct).ConfigureAwait(false)
        ?? throw new InvalidOperationException("No release of Habbo's HTML client is downloaded.");

    private async Task<HabboClientTemplatesPreview> PreviewAsync(
        HabboClientRelease release,
        CancellationToken ct
    )
    {
        var last = await ReadBuildAsync(ct).ConfigureAwait(false);
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);
        var rows = await dbCtx
            .AssetBundles.AsNoTracking()
            .Where(x => x.Kind == AssetBundleKind.Template)
            .ToDictionaryAsync(x => x.Name, ct)
            .ConfigureAwait(false);
        var habs = ReleaseTemplates.Habs(release);
        var ours = BuiltTemplates(rows.Values);
        var suffix = ":" + ReleaseTemplates.HashOf(habs);

        return new HabboClientTemplatesPreview
        {
            Version = release.Version,
            Environment = release.Environment,
            TakenVersion = last?.TemplatesVersion,
            // Before the first build nothing waits: that build takes them by itself.
            Items =
                ours.Count == 0
                || ours.All(x => x.Revision!.EndsWith(suffix, StringComparison.Ordinal))
                    ? []
                    : [.. TemplateChanges(release, habs, rows, last?.TemplateHashes ?? [])],
        };
    }

    public async Task<ImmutableArray<HabboClientTemplateComparison>> CompareTemplatesAsync(
        CancellationToken ct
    )
    {
        var release = await OpenReleaseAsync(ct).ConfigureAwait(false);
        var waiting = (await PreviewAsync(release, ct).ConfigureAwait(false)).Items;

        if (waiting.IsEmpty)
            return [];

        var unread = new Dictionary<string, string>(StringComparer.Ordinal);
        var packed = ReleaseTemplates.Pack(
            release,
            waiting.Select(x => x.Library).ToHashSet(StringComparer.Ordinal).Contains,
            (library, problem) => unread[library] = problem,
            _ => { },
            logger
        ) ?? throw new InvalidOperationException(ReleaseTemplates.NoWindowManager(release));
        var compared = ImmutableArray.CreateBuilder<HabboClientTemplateComparison>(waiting.Length);

        foreach (var (library, change) in waiting.Select(x => (x.Library, x.Change)))
        {
            var comparison = new HabboClientTemplateComparison
            {
                Library = library,
                Change = change,
                Result = AssetCompareResult.Unreadable,
                Problem = unread.GetValueOrDefault(library),
            };

            if (comparison.Problem is null)
            {
                try
                {
                    var found = BundleComparer.CompareFiles(
                        change == HabboClientTemplateChange.Add
                            ? NO_FILES
                            : await HotelTemplatesAsync(library, ct).ConfigureAwait(false),
                        packed.Bundles.GetValueOrDefault(library) ?? NO_FILES
                    );

                    comparison = comparison with
                    {
                        Result = found.Result,
                        StampBefore = found.StampBefore,
                        StampAfter = found.StampAfter,
                        Windows = found.Windows,
                        Entries = found.Entries,
                        EntriesChanged = found.EntriesChanged,
                    };
                }
                catch (Exception ex) when (ex is IOException or AssetFormatException)
                {
                    comparison = comparison with
                    {
                        Problem = $"The hotel's bundle could not be read: {ex.Message}",
                    };
                }
            }

            compared.Add(comparison);
        }

        return compared.MoveToImmutable();
    }

    public async Task<byte[]?> ReadTemplateImageAsync(
        string library,
        string entry,
        bool current,
        CancellationToken ct
    )
    {
        if (!BundleComparer.IsImage(entry) || !store.IsValidName(library))
            return null;

        if (!current)
            return ReleaseTemplates
                .Pack(
                    await OpenReleaseAsync(ct).ConfigureAwait(false),
                    x => x == library,
                    (_, _) => { },
                    _ => { },
                    logger
                )
                ?.Bundles.GetValueOrDefault(library)
                ?.GetValueOrDefault(entry);

        try
        {
            return (await HotelTemplatesAsync(library, ct).ConfigureAwait(false)).GetValueOrDefault(
                entry
            );
        }
        catch (Exception ex) when (ex is IOException or AssetFormatException)
        {
            return null;
        }
    }

    /// <summary>The files of the hotel's bundle of a library's templates, as the store holds it.</summary>
    private async Task<IReadOnlyDictionary<string, byte[]>> HotelTemplatesAsync(
        string library,
        CancellationToken ct
    ) =>
        BundleComparer.Read(
            await File.ReadAllBytesAsync(store.FullPathOf(AssetBundleKind.Template, library), ct)
                .ConfigureAwait(false)
        );

    /// <summary>
    /// The window template bundles (<see cref="ClientTemplates"/>): one for each library of the
    /// client's (<see cref="ReleaseTemplates.IsPacked"/>) with a <c>&lt;layout&gt;</c> or a bitmap. All
    /// are stamped with the release's libraries and built together; a bundle of a library the release
    /// no longer has is taken away, and an uploaded one left alone. The first build takes them by
    /// itself. After it, a release whose libraries would change them (<see cref="TemplateChanges"/>)
    /// is built from only with <paramref name="take"/>: without it the templates stay as they are,
    /// and null is returned, as when they are up to date.
    /// </summary>
    private async Task<TemplatesBuilt?> TemplatesAsync(
        TurboDbContext dbCtx,
        HabboClientRelease release,
        bool force,
        bool take,
        Action<string> log,
        Action<string> note,
        CancellationToken ct
    )
    {
        var habs = ReleaseTemplates.Habs(release);
        var hash = ReleaseTemplates.HashOf(habs);
        var revision = $"{TEMPLATES_PREFIX}{TEMPLATES_BUILD}:{hash}";
        var rows = await dbCtx
            .AssetBundles.Where(x => x.Kind == AssetBundleKind.Template)
            .ToDictionaryAsync(x => x.Name, ct)
            .ConfigureAwait(false);
        var ours = BuiltTemplates(rows.Values);

        if (!force && ours.Count > 0 && ours.All(x => x.Revision == revision && x.Error is null))
            return null;

        // Built from other libraries than this release's: what Habbo changed waits to be taken in.
        if (
            !take
            && ours.Any(x => !x.Revision!.EndsWith(":" + hash, StringComparison.Ordinal))
            && TemplateChanges(
                release,
                habs,
                rows,
                (await ReadBuildAsync(ct).ConfigureAwait(false))?.TemplateHashes ?? []
            )
                is { Count: > 0 } waiting
        )
        {
            note(
                $"{waiting.Count} libraries of Habbo's HTML client {release.Version} would change the window templates: they are left as they are until taken in under Sync & publish, From Habbo."
            );

            return null;
        }

        var packed = ReleaseTemplates.Pack(
            release,
            _ => true,
            (_, problem) => note(problem),
            note,
            logger
        );

        if (packed is null)
        {
            note(ReleaseTemplates.NoWindowManager(release));

            return new TemplatesBuilt(0, [], [], null);
        }

        var built = 0;

        foreach (var (library, files) in packed.Bundles)
        {
            var row = rows.GetValueOrDefault(library);

            if (row?.Source == AssetBundleSource.Upload)
            {
                note($"{library} is the hotel's own upload: left as it is.");

                continue;
            }

            if (!store.IsValidName(library))
                continue;

            await SaveAsync(dbCtx, row, library, files, revision, release.Version, ct)
                .ConfigureAwait(false);
            built++;
        }

        foreach (var gone in ours.Where(x => !packed.Bundles.ContainsKey(x.Name)))
        {
            store.Delete(AssetBundleKind.Template, gone.Name);
            dbCtx.AssetBundles.Remove(gone);
        }

        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        foreach (var problem in packed.Problems)
            log($"Template problem: {problem}");

        log(
            $"Built {built} template bundles from Habbo's HTML client {release.Version}; {packed.Problems.Count} problems."
        );

        return new TemplatesBuilt(
            built,
            [.. packed.Bundles.Keys.Order(StringComparer.Ordinal)],
            packed.Problems,
            habs.Where(x => ReleaseTemplates.IsPacked(x.Key))
                .ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal)
        );
    }

    /// <summary>A bundle written through the store, and its row kept as one the hotel built.</summary>
    private async Task SaveAsync(
        TurboDbContext dbCtx,
        AssetBundleEntity? row,
        string library,
        Dictionary<string, byte[]> files,
        string revision,
        string version,
        CancellationToken ct
    )
    {
        var bundle = NitroBundle.Create(files).Write();
        var hash = await store
            .WriteAsync(AssetBundleKind.Template, library, bundle, ct)
            .ConfigureAwait(false);

        if (row is null)
        {
            row = new AssetBundleEntity
            {
                Kind = AssetBundleKind.Template,
                Name = library,
                Source = AssetBundleSource.Built,
            };
            dbCtx.AssetBundles.Add(row);
        }

        row.Source = AssetBundleSource.Built;
        row.Revision = revision;
        row.Hash = hash;
        row.Size = bundle.LongLength;
        row.Error = null;
        row.Retry = false;
        row.UpdatedAt = time.GetUtcNow().UtcDateTime;

        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
        logger.LogInformation(
            "Built {Library} from Habbo's HTML client {Version}: {Bytes} bytes ({Hash})",
            library,
            version,
            bundle.LongLength,
            hash
        );
    }

    /// <summary>
    /// What the moved numbers add to the avatar render bundle's stamp, so it is built again when
    /// one of Habbo's effects, or a part a hand item is drawn from, is given another number;
    /// nothing while none has.
    /// </summary>
    private static string MovedStamp(Dictionary<int, int> effects, Dictionary<int, int> carried)
    {
        if (effects.Count == 0 && carried.Count == 0)
            return string.Empty;

        static string Pairs(Dictionary<int, int> moved) =>
            string.Join(
                ',',
                moved
                    .OrderBy(x => x.Key)
                    .Select(x => string.Create(CultureInfo.InvariantCulture, $"{x.Key}>{x.Value}"))
            );

        return "+"
            + Convert.ToHexStringLower(
                SHA256.HashData(Encoding.UTF8.GetBytes($"{Pairs(effects)};{Pairs(carried)}"))
            )[..8];
    }
}
