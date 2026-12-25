using System;
using System.Linq;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Habbo.Libraries;

/// <summary>Shared URL and client-download conventions for discovery and sync.</summary>
public static class HabboAssetUrls
{
    public const string CLIENT_PREFIX = "client:";

    public const string NOT_A_FILE =
        "Habbo answered with a page, not the file; its filter may have refused the request.";

    public static string Furniture(HabboUrls urls, string domain, HabboLibrary library) =>
        urls
            .FurnitureFile.Replace("{domain}", domain, StringComparison.Ordinal)
            .Replace("{revision}", library.Revision, StringComparison.Ordinal)
            .Replace(
                "{name}",
                Uri.EscapeDataString(library.Download ?? library.Name),
                StringComparison.Ordinal
            );

    /// <summary>A furniture's icon at its revision, <c>chair*3</c> as <c>chair_3</c>.</summary>
    public static string FurnitureIcon(
        HabboUrls urls,
        string domain,
        string revision,
        string className
    ) =>
        urls
            .FurnitureIcon.Replace("{domain}", domain, StringComparison.Ordinal)
            .Replace("{revision}", revision, StringComparison.Ordinal)
            .Replace(
                "{name}",
                Uri.EscapeDataString(className.Replace('*', '_')),
                StringComparison.Ordinal
            );

    public static string File(HabboUrls urls, AssetBundleKind kind, string domain, string name) =>
        (
            kind switch
            {
                AssetBundleKind.Badge => urls.BadgeFile,
                AssetBundleKind.CatalogIcon or AssetBundleKind.CatalogImage => urls.CatalogFile,
                AssetBundleKind.LibraryImage => urls.LibraryFile,
                AssetBundleKind.Sound => urls.SoundFile,
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
            }
        )
            .Replace("{domain}", domain, StringComparison.Ordinal)
            .Replace("{name}", PathOf(name), StringComparison.Ordinal);

    /// <summary>Whether Habbo answered with a page (its filter's refusal) rather than a file.</summary>
    public static bool IsPage(ReadOnlySpan<byte> data)
    {
        foreach (var b in data)
        {
            if (char.IsWhiteSpace((char)b))
                continue;

            return b == (byte)'<';
        }

        return false;
    }

    /// <summary>
    /// Where Habbo's image library is on <paramref name="domain"/>'s hotel:
    /// <see cref="HabboUrls.LibraryFile"/> without a picture's path
    /// (<c>https://images.habbo.com/c_images/</c>).
    /// </summary>
    public static string Library(HabboUrls urls, string domain) =>
        File(urls, AssetBundleKind.LibraryImage, domain, "");

    /// <summary>A file's name in an address; an image library's picture is named with its folders.</summary>
    private static string PathOf(string name) =>
        string.Join('/', name.Split('/').Select(Uri.EscapeDataString));

    public static string Gordon(HabboUrls urls, string domain, string revision, string name) =>
        urls
            .GordonFile.Replace("{domain}", domain, StringComparison.Ordinal)
            .Replace("{revision}", revision, StringComparison.Ordinal)
            .Replace("{name}", Uri.EscapeDataString(name), StringComparison.Ordinal);
}
