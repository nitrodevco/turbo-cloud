using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Database.Entities.Assets;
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
/// </summary>
internal sealed class PublishedAddresses(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IGamedataVariableService variables
)
{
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
    )
    {
        var root = publicUrl.Trim().TrimEnd('/');

        return ADDRESSES
            .Where(x => held.Contains(x.Kind))
            .ToDictionary(
                x => x.Variable,
                x => $"{root}/{AssetBundleStore.FolderOf(x.Kind)}/{x.Name}",
                StringComparer.Ordinal
            );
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

        if (
            !Uri.TryCreate(target.PublicUrl, UriKind.Absolute, out var url)
            || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps)
        )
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
}
