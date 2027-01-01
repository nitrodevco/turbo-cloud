using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Database.Entities.Assets;
using Turbo.Habbo;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Players;

namespace Turbo.Gamedata.Assets.Publishing;

/// <summary>
/// The client's picture addresses (<see cref="ClientImageVariables"/>), pointed at the target a
/// publish sent the hotel's pictures to: each is the target's public URL, the kind's folder
/// (<see cref="AssetBundleStore.FolderOf"/>) and what the client puts a picture's name in, as
/// nitro-studio's <c>buildConfigUrls</c> writes them. The client has no other host to fall back
/// on, so a kind's address moves only to a target that holds that kind: after a publish that sent
/// every file, and only for a kind the hotel holds pictures of that are not all staff uploads (a
/// few uploads alone are no image library, and the address may name a host that has the rest).
/// The addresses of the bundles (<see cref="ClientBundleVariables"/>) are only given to a hotel
/// that has none, and a publish never moves them.
/// </summary>
internal sealed class PublishedAddresses(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IGamedataVariableService variables,
    IAssetSyncService sync
)
{
    private const string BUNDLE_NAME = "%libname%.nitro";

    /// <summary>What Habbo's own pictures' addresses start with, in every one of its countries.</summary>
    private static readonly string HABBO_PICTURES = HabboUrls.LIBRARY_FILE[
        ..HabboUrls.LIBRARY_FILE.IndexOf("{domain}", StringComparison.Ordinal)
    ];

    /// <summary>
    /// The bundle kinds a sync takes all of Habbo's of. Not the client's own (templates, room):
    /// a hotel may have only some of those.
    /// </summary>
    private static readonly IReadOnlyList<(AssetBundleKind Kind, string Variable)> BUNDLES =
    [
        (AssetBundleKind.Furniture, ClientBundleVariables.FURNITURE),
        (AssetBundleKind.Figure, ClientBundleVariables.AVATAR),
        (AssetBundleKind.Effect, ClientBundleVariables.EFFECTS),
        (AssetBundleKind.Pet, ClientBundleVariables.PETS),
    ];

    /// <summary>Each picture kind's client variable, and what follows the kind's folder in it.</summary>
    internal static readonly IReadOnlyList<(
        AssetBundleKind Kind,
        string Variable,
        string Name
    )> ADDRESSES =
    [
        (AssetBundleKind.LibraryImage, ClientImageVariables.IMAGE_LIBRARY, ""),
        (AssetBundleKind.CatalogImage, ClientImageVariables.CATALOG_IMAGE, "%name%.gif"),
        (AssetBundleKind.CatalogIcon, ClientImageVariables.CATALOG_ICON, "icon_%name%.png"),
        (AssetBundleKind.FurniIcon, ClientImageVariables.FURNI_ICON, "%libname%%param%_icon.png"),
        (AssetBundleKind.Badge, ClientImageVariables.BADGE, "%badgename%.gif"),
    ];

    /// <summary>
    /// The address of each kind <paramref name="held"/> under <paramref name="publicUrl"/>, by its
    /// variable: <c>https://assets.example.com/c_images/</c> for the image library.
    /// </summary>
    internal static Dictionary<string, string> Of(
        string publicUrl,
        IReadOnlySet<AssetBundleKind> held
    ) =>
        ADDRESSES
            .Where(x => held.Contains(x.Kind))
            .ToDictionary(
                x => x.Variable,
                x => AddressOf(publicUrl, x.Kind, x.Name),
                StringComparer.Ordinal
            );

    /// <summary>
    /// Where players load the hotel's own image library from, by where it publishes
    /// (<paramref name="targets"/>, each a public URL) and the client's picture addresses
    /// (<paramref name="variables"/>, by variable): the published one the client uses, else the
    /// first published, else the one the client uses though the hotel sends its files there some
    /// other way. The library's own variable may still name Habbo's while the other pictures are
    /// the hotel's, and then the library is beside them, as the asset folder is laid out. Null when
    /// every one is Habbo's or not https.
    /// </summary>
    internal static string? LibraryOf(
        IEnumerable<string> targets,
        IReadOnlyDictionary<string, string> variables
    )
    {
        var used = ADDRESSES
            .Select(x =>
            {
                if (!variables.TryGetValue(x.Variable, out var address))
                    return null;

                if (x.Kind == AssetBundleKind.LibraryImage)
                    return Secure(address) is { } library ? $"{library.TrimEnd('/')}/" : null;

                var ending = $"/{AssetBundleStore.FolderOf(x.Kind)}/{x.Name}";

                return address.EndsWith(ending, StringComparison.Ordinal)
                    ? LibraryAt(address[..^ending.Length])
                    : null;
            })
            .OfType<string>()
            .Where(x => !x.StartsWith(HABBO_PICTURES, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var published = targets.Select(LibraryAt).OfType<string>().ToList();

        return used.FirstOrDefault(x => published.Contains(x, StringComparer.OrdinalIgnoreCase))
            ?? published.FirstOrDefault()
            ?? used.FirstOrDefault();

        static string? LibraryAt(string publicUrl) =>
            Secure(publicUrl) is { } root
                ? AddressOf(root, AssetBundleKind.LibraryImage, "")
                : null;

        // The client asks for these over https whatever they say, which a host of http alone has not.
        static string? Secure(string address) =>
            address.TrimStart().StartsWith("http:", StringComparison.OrdinalIgnoreCase)
                ? null
                : HttpsAddress.Of(address);
    }

    /// <summary>
    /// Points the addresses of the kinds the hotel holds at the target, in one change set by the
    /// player; what it did or why it did not, in words for the job's log, and null when every
    /// address already pointed there or the hotel holds none of the kinds.
    /// </summary>
    public async Task<string?> ApplyAsync(
        AssetPublishTargetEntity target,
        PlayerId player,
        CancellationToken ct
    )
    {
        if (target.PublicUrl.Length == 0)
            return "The target has no public URL, so the client's picture addresses are left as they are.";

        if (!IsWebAddress(target.PublicUrl))
            return $"The target's public URL ({target.PublicUrl}) is not an http(s) address, so the client's picture addresses are left as they are.";

        var kinds = ADDRESSES.Select(x => x.Kind).ToList();
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var held = (
            await dbCtx
                .AssetBundles.AsNoTracking()
                .Where(x =>
                    kinds.Contains(x.Kind) && x.Hash != null && x.Source != AssetBundleSource.Upload
                )
                .Select(x => x.Kind)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToHashSet();
        var addresses = Of(target.PublicUrl, held);

        if (addresses.Count == 0)
            return null;

        var changeSet = await variables
            .SetAsync(
                addresses.ToDictionary(
                    x => x.Key,
                    x => JsonSerializer.Serialize(x.Value),
                    StringComparer.Ordinal
                ),
                $"Pointed the client's pictures at {target.Name}",
                player,
                ct
            )
            .ConfigureAwait(false);

        return changeSet is null
            ? null
            : $"The client loads its pictures from here now: {string.Join(", ", addresses.Keys.Order(StringComparer.Ordinal))}.";
    }

    /// <summary>
    /// Gives a hotel that has no address of a bundle kind the target's, once it has everything
    /// Habbo has of that kind: with only some, players would see the rest as placeholders. What it
    /// did, or which kinds are still short, in words for the job's log; null when the hotel has the
    /// addresses, or the target has none to give.
    /// </summary>
    public async Task<string?> AddBundlesAsync(
        AssetPublishTargetEntity target,
        CancellationToken ct
    )
    {
        if (!IsWebAddress(target.PublicUrl))
            return null;

        var keys = BUNDLES.Select(x => x.Variable).ToList();
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var known = await dbCtx
            .GamedataVariables.AsNoTracking()
            .Where(x => keys.Contains(x.Key))
            .Select(x => x.Key)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var wanted = BUNDLES.Where(x => !known.Contains(x.Variable)).ToList();

        // Asked only now: it reads Habbo's lists.
        if (wanted.Count == 0)
            return null;

        var preview = await sync.PreviewAsync(relist: false, ct).ConfigureAwait(false);
        var whole = preview
            .Kinds.Where(x => x is { Listed: true, HabboLibraries: > 0, New: 0 })
            .Select(x => x.Kind)
            .ToHashSet();
        var said = new List<string>();
        var added = wanted
            .Where(x => whole.Contains(x.Kind))
            .ToDictionary(
                x => x.Variable,
                x => JsonSerializer.Serialize(AddressOf(target.PublicUrl, x.Kind, BUNDLE_NAME)),
                StringComparer.Ordinal
            );

        if (
            added.Count > 0
            && await variables
                .SeedAsync(added, $"Pointed the client's bundles at {target.Name}", ct)
                .ConfigureAwait(false)
                is not null
        )
            said.Add($"The client loads its bundles from here now: {Listed(added.Keys)}.");

        if (added.Count < wanted.Count)
            said.Add(
                $"Not pointed here yet, as the hotel lacks some of what Habbo has: {Listed(wanted.Select(x => x.Variable).Except(added.Keys))}. Sync from Habbo, then publish again."
            );

        return said.Count == 0 ? null : string.Join(" ", said);

        static string Listed(IEnumerable<string> names) =>
            string.Join(", ", names.Order(StringComparer.Ordinal));
    }

    private static string AddressOf(string publicUrl, AssetBundleKind kind, string name) =>
        $"{publicUrl.Trim().TrimEnd('/')}/{AssetBundleStore.FolderOf(kind)}/{name}";

    private static bool IsWebAddress(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var url)
        && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps);
}
