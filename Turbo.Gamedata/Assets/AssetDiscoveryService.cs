using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Assets;
using Turbo.Assets.Nitro;
using Turbo.Database.Context;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Habbo;
using Turbo.Gamedata.Habbo.Client;
using Turbo.Gamedata.HotelView;
using Turbo.Gamedata.Variables;
using Turbo.Habbo;
using Turbo.Habbo.Client;
using Turbo.Habbo.Libraries;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Gamedata.Assets;

/// <summary>Reads Habbo's current asset lists and probes files that its maps do not name.</summary>
internal sealed class AssetDiscoveryService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IOptions<AssetBundleConfig> config,
    IOptions<GamedataConfig> gamedataConfig,
    HabboGamedataClient habbo,
    HabboClientService client,
    IAssetBundleStore store,
    TimeProvider time,
    ILogger<AssetDiscoveryService> logger
)
{
    /// <summary>
    /// Reads Habbo's external texts for posters and badges; unreadable texts leave those kinds
    /// out of this discovery run while the rest of the listing continues.
    /// </summary>
    private async Task<byte[]?> TextsAsync(string domain, Action<string> log, CancellationToken ct)
    {
        try
        {
            return await habbo.GetExternalTextsAsync(domain, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(
                ex,
                "Habbo's external texts could not be read for its posters and badges"
            );
            log($"Posters and badges left out: Habbo's texts could not be read ({ex.Message}).");

            return null;
        }
    }

    internal async Task<AssetDiscoveryResult> DiscoverAsync(
        Action<string> log,
        bool probe,
        CancellationToken ct
    )
    {
        var domain = gamedataConfig.Value.HabboDomain;
        var variables = await habbo.GetExternalVariablesAsync(domain, ct).ConfigureAwait(false);
        var revision = HabboGamedataClient.RevisionOf(variables)
            ?? throw new HttpRequestException(
                $"habbo.{domain}'s external variables name no client revision."
            );

        log($"habbo.{domain} serves client revision {revision}.");

        var texts = await TextsAsync(domain, log, ct).ConfigureAwait(false);
        var posters = texts is null ? [] : FurnitureAssetNames.PosterIds(texts);

        if (texts is not null)
            log($"Habbo's texts name {posters.Length} posters.");

        var furniture = HabboAssetLists.Furniture(
            await habbo.GetFurnitureDataAsync(domain, ct).ConfigureAwait(false),
            posters
        );
        var figures = await ListFromMapAsync(
                domain,
                revision,
                HabboAssetLists.FIGURE_MAP,
                HabboAssetLists.Figures,
                log,
                ct
            )
            .ConfigureAwait(false);
        var effects = await ListFromMapAsync(
                domain,
                revision,
                HabboAssetLists.EFFECT_MAP,
                HabboAssetLists.Effects,
                log,
                ct
            )
            .ConfigureAwait(false);
        var pets = HabboAssetLists.Pets(
            variables.GetValueOrDefault(HabboAssetLists.PET_CONFIGURATION_VARIABLE),
            revision
        );
        var had = await HadFilesAsync(ct).ConfigureAwait(false);
        var numbered = new Dictionary<AssetBundleKind, List<HabboLibrary>>();

        foreach (var set in HabboFileLists.NUMBERED)
            numbered[set.Kind] = await NumberedAsync(set, domain, had[set.Kind], probe, log, ct)
                .ConfigureAwait(false);

        var listedAt = time.GetUtcNow().UtcDateTime;
        var (room, release) = await RoomAsync(revision, log, ct).ConfigureAwait(false);
        // The library's catalog pictures are the catalog's, and its badges the badges', whatever
        // names them.
        var pictures = (await CatalogImagesAsync(ct).ConfigureAwait(false))
            .Concat(
                await LibraryImagesAsync(
                        variables.GetValueOrDefault(ClientGamePictures.HABBICONS_HASH),
                        ct
                    )
                    .ConfigureAwait(false)
            )
            .ToLookup(x => x.Kind);
        var lists = new AssetDiscoveryResult(
            domain,
            revision,
            listedAt,
            furniture,
            figures,
            effects,
            pets,
            room,
            texts is null
                ? null
                : Once(
                    (
                        await BadgesAsync(texts, domain, had[AssetBundleKind.Badge], probe, log, ct)
                            .ConfigureAwait(false)
                    ).Concat(
                        pictures[AssetBundleKind.Badge]
                            .Where(x => !CanadianBadges.IsPicture(x.Name))
                    )
                ),
            Once(
                numbered[AssetBundleKind.CatalogIcon].Concat(pictures[AssetBundleKind.CatalogIcon])
            ),
            Once(pictures[AssetBundleKind.CatalogImage]),
            Once(pictures[AssetBundleKind.LibraryImage]),
            numbered[AssetBundleKind.Sound]
        )
        {
            Client = release,
        };

        return lists;

        // The hotel keeps a name once whatever its case; the first that names it is the one kept.
        static List<HabboLibrary> Once(IEnumerable<HabboLibrary> libraries) =>
            [.. libraries.DistinctBy(x => (x.Kind, x.Name), AssetSyncPlan.KEYS)];
    }

    /// <summary>
    /// The room's own libraries: each from Habbo's HTML client (<c>local_include/&lt;Name&gt;.hab</c>,
    /// at its file's SHA-256, so a changed one is taken again) when a release is downloaded and has
    /// it, as nitro-studio prefers it; else Habbo's gordon SWF at the client revision.
    /// </summary>
    private async Task<(List<HabboLibrary> Libraries, HabboClientRelease? Client)> RoomAsync(
        string revision,
        Action<string> log,
        CancellationToken ct
    )
    {
        HabboClientRelease? release = null;

        try
        {
            release = await client.OpenFollowedAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or AssetFormatException or JsonException)
        {
            logger.LogWarning(
                ex,
                "Habbo's HTML client could not be opened; the room libraries come from gordon"
            );
            log(
                $"Habbo's HTML client could not be opened ({ex.Message}); the room libraries come from gordon."
            );
        }

        var libraries = HabboFileLists.Room(revision);

        if (release is null)
            return (libraries, null);

        var fromClient = 0;

        for (var i = 0; i < libraries.Count; i++)
        {
            var path = $"local_include/{libraries[i].Name}.hab";

            if (release.FileHashes.TryGetValue(path, out var sha256))
            {
                libraries[i] = libraries[i] with
                {
                    Revision = sha256,
                    Download = HabboAssetUrls.CLIENT_PREFIX + path,
                };
                fromClient++;
            }
        }

        log($"{fromClient} room libraries come from Habbo's HTML client {release.Version}.");

        return (libraries, release);
    }

    /// <summary>The files the hotel has of each kind of Habbo's that is found by asking for it, by name.</summary>
    private async Task<Dictionary<AssetBundleKind, HashSet<string>>> HadFilesAsync(
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        AssetBundleKind[] kinds =
        [
            AssetBundleKind.Badge,
            .. HabboFileLists.NUMBERED.Select(x => x.Kind),
        ];
        var rows = await dbCtx
            .AssetBundles.AsNoTracking()
            .Where(x => kinds.Contains(x.Kind) && x.Hash != null)
            .Select(x => new { x.Kind, x.Name })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return kinds.ToDictionary(
            x => x,
            x => rows.Where(r => r.Kind == x).Select(r => r.Name).ToHashSet(StringComparer.Ordinal)
        );
    }

    /// <summary>
    /// A numbered set's files: those the hotel has, and - when <paramref name="probe"/> - each Habbo
    /// has above them (<see cref="HabboFileSearch.NumberedAsync"/>). A question Habbo does not answer
    /// stops the asking; the next sync goes on from there.
    /// </summary>
    private async Task<List<HabboLibrary>> NumberedAsync(
        HabboFileLists.NumberedSet set,
        string domain,
        HashSet<string> had,
        bool probe,
        Action<string> log,
        CancellationToken ct
    )
    {
        var numbers = had.Select(set.NumberOf).OfType<int>().ToHashSet();

        if (probe)
        {
            var (_, found, unanswered) = await HabboFileSearch
                .NumberedAsync(
                    set,
                    numbers,
                    (number, token) =>
                        habbo.ExistsAsync(
                            HabboAssetUrls.File(
                                config.Value.Urls(),
                                set.Kind,
                                domain,
                                set.FileOf(number)
                            ),
                            token
                        ),
                    ct
                )
                .ConfigureAwait(false);

            numbers.UnionWith(found);
            log(
                $"{set.Pattern.Replace("{0}", "<n>", StringComparison.Ordinal)}: {found.Count} new found by asking Habbo{(unanswered ? "; it stopped answering, so the next sync goes on from there" : "")}."
            );
        }

        return
        [
            .. numbers
                .Order()
                .Select(n => new HabboLibrary(
                    set.Kind,
                    set.FileOf(n),
                    HabboFileLists.STABLE,
                    null
                )),
        ];
    }

    /// <summary>
    /// The badges: each Habbo's texts name, each the hotel has, and - when <paramref name="probe"/> -
    /// the achievements' levels above the highest of each that no text names
    /// (<see cref="HabboFileSearch.BadgeLevelsAsync"/>).
    /// </summary>
    private async Task<List<HabboLibrary>> BadgesAsync(
        byte[] texts,
        string domain,
        HashSet<string> had,
        bool probe,
        Action<string> log,
        CancellationToken ct
    )
    {
        var codes = HabboFileLists.TextedBadges(texts);

        foreach (var name in had.Where(x => !CanadianBadges.IsPicture(x)))
            codes.Add(Path.GetFileNameWithoutExtension(name));

        if (probe)
        {
            var highest = codes
                .Select(HabboFileLists.AchievementLevel)
                .OfType<(string Base, int Level)>()
                .GroupBy(x => x.Base, StringComparer.Ordinal)
                .Select(x => (Base: x.Key, Level: x.Max(y => y.Level)))
                .ToList();
            var (found, _) = await HabboFileSearch
                .BadgeLevelsAsync(
                    highest,
                    (code, token) =>
                        habbo.ExistsAsync(
                            HabboAssetUrls.File(
                                config.Value.Urls(),
                                AssetBundleKind.Badge,
                                domain,
                                HabboFileLists.BadgeFile(code)
                            ),
                            refusedIsNone: false,
                            token
                        ),
                    ct
                )
                .ConfigureAwait(false);

            foreach (var code in found)
                codes.Add(code);

            log($"Badges: {found.Count} achievement levels no text names found by asking Habbo.");
        }

        var kept = new List<string>(codes.Count);

        foreach (var casings in codes.GroupBy(x => x, StringComparer.OrdinalIgnoreCase))
            kept.Add(
                await OneCasingAsync([.. casings], domain, had, probe, ct).ConfigureAwait(false)
            );

        return [.. kept.Select(HabboFileLists.Badge).Where(x => store.IsValidName(x.Name))];
    }

    /// <summary>
    /// Habbo's texts name some badges twice, in casings that differ
    /// (<c>ACH_TetraBlokDailyWinner</c> and <c>ACH_TetrablokDailyWinner</c>), and its host serves
    /// only one of them; the hotel keeps a name once whatever its case. The one kept is the one the
    /// hotel has, else the first Habbo has, else - or when not asking - the first.
    /// </summary>
    private async Task<string> OneCasingAsync(
        List<string> casings,
        string domain,
        HashSet<string> had,
        bool probe,
        CancellationToken ct
    )
    {
        if (casings.Count == 1)
            return casings[0];

        var hotels = casings.FirstOrDefault(x => had.Contains(HabboFileLists.BadgeFile(x)));

        if (hotels is not null || !probe)
            return hotels ?? casings[0];

        foreach (var casing in casings)
        {
            var url = HabboAssetUrls.File(
                config.Value.Urls(),
                AssetBundleKind.Badge,
                domain,
                HabboFileLists.BadgeFile(casing)
            );

            if (await habbo.ExistsAsync(url, ct).ConfigureAwait(false) == true)
                return casing;
        }

        return casings[0];
    }

    /// <summary>The headers and teasers the hotel's catalog pages name.</summary>
    private async Task<List<HabboLibrary>> CatalogImagesAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var pages = await dbCtx
            .CatalogPages.AsNoTracking()
            .Select(x => x.ImageData)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return
        [
            .. HabboFileLists.CatalogImages(pages).Where(x => store.IsValidName(x.Kind, x.Name)),
        ];
    }

    /// <summary>
    /// Every image library picture the hotel's clients are shown: the reception's
    /// (<see cref="HotelViewPictures.Shown"/>: what its variables in use name, its promo articles',
    /// its expiring pages' teasers, its community goals' meters and prizes), the rest of the
    /// client's (<see cref="ClientLibraryPictures.Shown"/>: what its code names, what the hotel's
    /// other variables and window templates address, its featured items' and calendar gifts') and
    /// those named after what the hotel has (<see cref="ClientGamePictures"/>). A variable that
    /// names one by its full address at Habbo counts as one that names it under the library, which
    /// a publish makes it (<see cref="Publishing.PublishedAddresses"/>).
    /// </summary>
    private async Task<List<HabboLibrary>> LibraryImagesAsync(
        string? habbiconsHash,
        CancellationToken ct
    )
    {
        var addresses = new HabboLibraryAddresses(config.Value.Urls());
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var variables = await dbCtx
            .GamedataVariables.AsNoTracking()
            .Where(x => x.SettingPath == null && x.LinkedFile == null)
            .Select(x => new { x.Key, x.Value })
            .ToDictionaryAsync(
                x => x.Key,
                x => addresses.OntoLibrary(x.Value),
                StringComparer.Ordinal,
                ct
            )
            .ConfigureAwait(false);
        var articles = await dbCtx
            .PromoArticles.AsNoTracking()
            .Select(x => x.ImageUrl)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var pages = await dbCtx
            .CatalogPageExpiries.AsNoTracking()
            .Select(x => x.CatalogPageEntity!.Name)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var goals = await dbCtx
            .CommunityGoals.AsNoTracking()
            .Select(x => x.Code)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var featured = await dbCtx
            .CatalogFeaturedItems.AsNoTracking()
            .Select(x => x.Image)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var gifts = await dbCtx
            .CampaignCalendarRewards.AsNoTracking()
            .Select(x => x.CustomImage)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var reception = HotelViewPictures.Shown(
            variables
                .Where(x => x.Key.StartsWith(HotelViewService.PREFIX, StringComparison.Ordinal))
                .ToDictionary(
                    x => x.Key,
                    x => ExternalVariablesFile.TextOf(x.Value),
                    StringComparer.Ordinal
                ),
            time.GetUtcNow(),
            articles,
            pages.OfType<string>(),
            goals
        );
        var client = ClientLibraryPictures.Shown(
            variables
                .Where(x => !GamedataVariableService.IsHotelView(x.Key))
                .ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal),
            await TemplateTextsAsync(ct).ConfigureAwait(false),
            featured.Concat(gifts).Where(x => !x.Contains("//", StringComparison.Ordinal))
        );

        var game = await ClientGamePictures
            .ShownAsync(dbCtx, variables, habbiconsHash, ct)
            .ConfigureAwait(false);

        return
        [
            .. HabboFileLists
                .LibraryImages(reception.Concat(client).Concat(game))
                .Where(x => store.IsValidName(x.Kind, x.Name)),
        ];
    }

    /// <summary>
    /// The texts of the hotel's window templates (each template bundle's <c>.json</c> and
    /// <c>.xml</c>), where a window names the library's pictures it draws. A bundle that does not
    /// read gives none, logged.
    /// </summary>
    private async Task<List<string>> TemplateTextsAsync(CancellationToken ct)
    {
        var texts = new List<string>();

        foreach (
            var name in store.NamesOnDisk(AssetBundleKind.Template).Order(StringComparer.Ordinal)
        )
        {
            try
            {
                var bundle = NitroBundle.Read(
                    await File.ReadAllBytesAsync(
                            store.FullPathOf(AssetBundleKind.Template, name),
                            ct
                        )
                        .ConfigureAwait(false)
                );

                texts.AddRange(
                    bundle
                        .Files.Where(x =>
                            x.Key.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                            || x.Key.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                        )
                        .Select(x => Encoding.UTF8.GetString(x.Value))
                );
            }
            catch (Exception ex) when (ex is IOException or AssetFormatException)
            {
                logger.LogWarning(
                    ex,
                    "The template bundle {Name} names no library pictures: it does not read",
                    name
                );
            }
        }

        return texts;
    }

    /// <summary>
    /// The libraries a map of Habbo's (the figure map, the effect map) lists. A map Habbo has not,
    /// or that does not read, leaves that kind out of this sync rather than failing the rest.
    /// </summary>
    private async Task<List<HabboLibrary>?> ListFromMapAsync(
        string domain,
        string revision,
        string map,
        Func<byte[], List<HabboLibrary>> parse,
        Action<string> log,
        CancellationToken ct
    )
    {
        var url = HabboAssetUrls.Gordon(config.Value.Urls(), domain, revision, map);

        try
        {
            if (await habbo.GetFileAsync(url, ct).ConfigureAwait(false) is { } file)
                return parse(file);

            logger.LogWarning(
                "Habbo has no {Map} at {Url}; its libraries are not synced",
                map,
                url
            );
            log($"Habbo has no {map} at {url}; its libraries are skipped.");
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Habbo's {Map} at {Url} could not be read", map, url);
            log($"{map} could not be read ({ex.Message}); its libraries are skipped.");
        }

        return null;
    }
}
