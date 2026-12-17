using System;
using System.Linq;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Gamedata.Assets;

/// <summary>Shared URL and client-download conventions for discovery and sync.</summary>
internal static class HabboAssetUrls
{
    public const string CLIENT_PREFIX = "client:";

    public const string NOT_A_FILE =
        "Habbo answered with a page, not the file; its filter may have refused the request.";

    public static string Furniture(GamedataConfig config, string domain, HabboLibrary library) =>
        config
            .FurnitureFileUrl.Replace("{domain}", domain, StringComparison.Ordinal)
            .Replace("{revision}", library.Revision, StringComparison.Ordinal)
            .Replace(
                "{name}",
                Uri.EscapeDataString(library.Download ?? library.Name),
                StringComparison.Ordinal
            );

    public static string File(
        AssetBundleConfig config,
        AssetBundleKind kind,
        string domain,
        string name
    ) =>
        (
            kind switch
            {
                AssetBundleKind.Badge => config.BadgeFileUrl,
                AssetBundleKind.CatalogIcon or AssetBundleKind.CatalogImage =>
                    config.CatalogFileUrl,
                AssetBundleKind.LibraryImage => config.LibraryFileUrl,
                AssetBundleKind.Sound => config.SoundFileUrl,
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
            }
        )
            .Replace("{domain}", domain, StringComparison.Ordinal)
            .Replace("{name}", PathOf(name), StringComparison.Ordinal);

    /// <summary>
    /// Whether an image library's address is Habbo's own, on whichever of its hotels: what
    /// <see cref="AssetBundleConfig.LibraryFileUrl"/> starts with, with or without a scheme
    /// (<c>//images.habbo.com/c_images/</c>, as Habbo's variables write it).
    /// </summary>
    public static bool IsHabboLibrary(AssetBundleConfig config, string address)
    {
        var habbo = WithoutScheme(config.LibraryFileUrl);
        var place = habbo.IndexOf('{');

        return WithoutScheme(address)
            .StartsWith(place < 0 ? habbo : habbo[..place], StringComparison.OrdinalIgnoreCase);
    }

    private static string WithoutScheme(string address)
    {
        var host = address.IndexOf("//", StringComparison.Ordinal);

        return host < 0 ? address : address[(host + 2)..];
    }

    /// <summary>A file's name in an address; an image library's picture is named with its folders.</summary>
    private static string PathOf(string name) =>
        string.Join('/', name.Split('/').Select(Uri.EscapeDataString));

    public static string Gordon(
        AssetBundleConfig config,
        string domain,
        string revision,
        string name
    ) =>
        config
            .GordonFileUrl.Replace("{domain}", domain, StringComparison.Ordinal)
            .Replace("{revision}", revision, StringComparison.Ordinal)
            .Replace("{name}", Uri.EscapeDataString(name), StringComparison.Ordinal);
}
