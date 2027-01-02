using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Turbo.Database.Context;
using Turbo.Database.Entities.Assets;
using Turbo.Gamedata.Assets;
using Turbo.Gamedata.Assets.Publishing;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Variables;
using Turbo.Habbo.Client;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.WebApi.Configuration;

namespace Turbo.Gamedata.ClientReleases.Imager;

/// <summary>
/// What the hotel has its imager draw from, by the names nitro-imager reads it under (its
/// <c>.env.example</c>).
/// <list type="bullet">
/// <item>The artwork is where players load it from, or where the hotel published it while its
/// client is told of no place. At a publish target that is a folder on this server it is read
/// from that folder, and at any other by its public address.</item>
/// <item>The gamedata files are the hotel's own, asked of its web host on this server, unless its
/// client loads one from somewhere else.</item>
/// </list>
/// What the hotel does not know is left out: the imager has a default for it, or says that it needs it.
/// </summary>
internal sealed class ImagerSettings(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IOptions<GamedataConfig> gamedata,
    IOptions<WebApiConfig> web
)
{
    private const string PET_TYPES = "IMAGER_PET_TYPES";

    private static readonly IReadOnlyList<Artwork> ARTWORK =
    [
        // Of the client's own libraries the imager needs this one alone.
        new(
            "IMAGER_TEMPLATES_URL",
            ClientBundleVariables.TEMPLATES,
            AssetBundleKind.Template,
            PublishedAddresses.BUNDLE_NAME,
            $"{ClientLibraries.AVATAR}{AssetBundleStore.EXTENSION}"
        ),
        new(
            "IMAGER_FIGURE_BUNDLE_URL",
            ClientBundleVariables.AVATAR,
            AssetBundleKind.Figure,
            PublishedAddresses.BUNDLE_NAME
        ),
        new(
            "IMAGER_EFFECT_BUNDLE_URL",
            ClientBundleVariables.EFFECTS,
            AssetBundleKind.Effect,
            PublishedAddresses.BUNDLE_NAME
        ),
        new(
            "IMAGER_PET_BUNDLE_URL",
            ClientBundleVariables.PETS,
            AssetBundleKind.Pet,
            PublishedAddresses.BUNDLE_NAME
        ),
        new(
            "IMAGER_FURNITURE_BUNDLE_URL",
            ClientBundleVariables.FURNITURE,
            AssetBundleKind.Furniture,
            PublishedAddresses.BUNDLE_NAME
        ),
        new(
            "IMAGER_BADGE_PART_URL",
            ClientImageVariables.BADGE_PARTS,
            AssetBundleKind.LibraryImage,
            ImageLibraryPaths.BADGE_PARTS,
            ImageLibraryPaths.BADGE_PARTS,
            // Only group badges are drawn from it, but without one the imager draws no avatar either.
            IsAlwaysGiven: true
        ),
    ];

    /// <summary>The client has no variable for the badge parts' table, which only an imager reads.</summary>
    private static readonly IReadOnlyList<(string Setting, string? Variable, string File)> FILES =
    [
        ("IMAGER_FIGUREMAP_URL", "figuremap.url", GamedataFiles.FIGURE_MAP),
        ("IMAGER_FIGUREDATA_URL", "figuredata.url", GamedataFiles.FIGURE_DATA),
        ("IMAGER_EFFECTMAP_URL", "effectmap.url", GamedataFiles.EFFECT_MAP),
        ("IMAGER_FURNIDATA_URL", "furnituredata.url", GamedataFiles.FURNITURE_DATA),
        ("IMAGER_BADGE_PARTS", null, GamedataFiles.BADGE_PARTS),
    ];

    private static readonly IReadOnlyList<string> VARIABLES =
    [
        .. ARTWORK.Select(x => x.Variable),
        .. FILES.Select(x => x.Variable).OfType<string>(),
        PublishedPets.PET_TYPES_VARIABLE,
    ];

    public async Task<IReadOnlyDictionary<string, string>> ReadAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        // One that follows a file of the hotel's has no address of its own.
        var variables = await dbCtx
            .GamedataVariables.AsNoTracking()
            .Where(x => VARIABLES.Contains(x.Key) && x.LinkedFile == null)
            .ToDictionaryAsync(x => x.Key, x => x.Value, StringComparer.Ordinal, ct)
            .ConfigureAwait(false);
        var targets = await dbCtx
            .AssetPublishTargets.AsNoTracking()
            .OrderBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var artwork in ARTWORK)
            Set(
                artwork.Setting,
                AddressIn(variables, artwork.Variable) is { } address
                    ? AtTarget(artwork, address, targets) ?? address
                    : await PublishedAsync(dbCtx, artwork, targets, ct).ConfigureAwait(false)
            );

        foreach (var (setting, variable, file) in FILES)
            Set(setting, FileAt(file, variable is null ? null : AddressIn(variables, variable)));

        Set(
            PET_TYPES,
            string.Join(
                ',',
                PublishedPets.TypesOf(variables.GetValueOrDefault(PublishedPets.PET_TYPES_VARIABLE))
            )
        );

        return settings;

        void Set(string name, string? value)
        {
            if (!string.IsNullOrEmpty(value))
                settings[name] = value;
        }
    }

    /// <summary>The address the client is given; null when it has none, or one that names no host.</summary>
    private static string? AddressIn(Dictionary<string, string> variables, string variable) =>
        ExternalVariablesFile.TextOf(variables.GetValueOrDefault(variable)).Trim() is var address
        && HttpsAddress.Of(address) is not null
            ? address
            : null;

    /// <summary>The artwork in the folder its address is served from, when that is one on this server.</summary>
    private static string? AtTarget(
        Artwork artwork,
        string address,
        List<AssetPublishTargetEntity> targets
    ) =>
        targets
            .Where(x => IsUnder(address, FolderOf(artwork.AddressAt(x.PublicUrl))))
            .Select(artwork.OnDisk)
            .FirstOrDefault(x => x is not null);

    /// <summary>
    /// The artwork at the first target it was published to. When it was to none, null, or where a
    /// publish will put it for what is always given.
    /// </summary>
    private static async Task<string?> PublishedAsync(
        TurboDbContext dbCtx,
        Artwork artwork,
        List<AssetPublishTargetEntity> targets,
        CancellationToken ct
    )
    {
        foreach (var target in targets)
        {
            var found = artwork.OnDisk(target)
                ?? (
                    PublishedAddresses.IsWebAddress(target.PublicUrl)
                        ? artwork.AddressAt(target.PublicUrl)
                        : null
                );

            if (
                found is not null
                && await dbCtx
                    .AssetPublishedFiles.AnyAsync(
                        x => x.TargetEntityId == target.Id && x.Path.StartsWith(artwork.Published),
                        ct
                    )
                    .ConfigureAwait(false)
            )
                return found;
        }

        return artwork.IsAlwaysGiven
            ? targets
                .Select(x => x.PublicUrl)
                .Where(PublishedAddresses.IsWebAddress)
                .Select(artwork.AddressAt)
                .FirstOrDefault()
            : null;
    }

    /// <summary>
    /// The hotel's own file by the address that is always the newest, or where the client loads
    /// another from; null when it is the hotel's and that serves none.
    /// </summary>
    private string? FileAt(string file, string? address)
    {
        if (
            address is not null
            && !IsUnder(address, $"{GamedataFiles.RootOf(gamedata.Value.PublicUrl)}/{file}/")
        )
            return address;

        return gamedata.Value.Enabled ? $"{HotelAddress()}{GamedataFiles.ROUTE}/{file}/0" : null;
    }

    /// <summary>The web host's address from this same server, which may listen on every address it has.</summary>
    private string HotelAddress()
    {
        var url = web.Value.Url.TrimEnd('/');

        foreach (var every in new[] { "://0.0.0.0", "://[::]", "://*", "://+" })
            url = url.Replace(every, "://127.0.0.1", StringComparison.Ordinal);

        return url;
    }

    /// <summary>Whether the address is in the folder (which ends in a slash), over http or https.</summary>
    private static bool IsUnder(string address, string folder) =>
        HttpsAddress.Of(folder) is { } root
        && HttpsAddress.Of(address)!.StartsWith(root, StringComparison.OrdinalIgnoreCase);

    private static string FolderOf(string address) => address[..(address.LastIndexOf('/') + 1)];

    /// <summary>One kind of what the imager draws from.</summary>
    /// <param name="Setting">What the imager reads its address under.</param>
    /// <param name="Variable">What the client does.</param>
    /// <param name="Name">What follows the kind's folder in the address.</param>
    /// <param name="Needs">What a target has to have been sent of the kind, by how its name starts.</param>
    /// <param name="IsAlwaysGiven">Whether the imager is told where it will be while it was published nowhere.</param>
    private sealed record Artwork(
        string Setting,
        string Variable,
        AssetBundleKind Kind,
        string Name,
        string Needs = "",
        bool IsAlwaysGiven = false
    )
    {
        /// <summary>How the paths of its published files start.</summary>
        public string Published => $"{AssetBundleStore.FolderOf(Kind)}/{Needs}";

        public string AddressAt(string publicUrl) =>
            PublishedAddresses.AddressOf(publicUrl, Kind, Name);

        /// <summary>The path at a target that is a folder on this server and has this in it; null at another.</summary>
        public string? OnDisk(AssetPublishTargetEntity target)
        {
            if (target.Protocol != PublishProtocol.Folder)
                return null;

            var path = Path.GetFullPath(
                Path.Combine(target.RemotePath, AssetBundleStore.FolderOf(Kind), Name)
            );

            return Directory.Exists(Path.GetDirectoryName(path)) ? path : null;
        }
    }
}
