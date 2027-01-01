using System;
using System.Linq;
using Turbo.Primitives.Gamedata;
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

    /// <summary>
    /// Where a file kept as Habbo serves it is. The Habbicons' sheets, which a hotel keeps in its
    /// image library (<see cref="ImageLibraryPaths.HABBICONS"/>), are beside Habbo's.
    /// </summary>
    public static string File(HabboUrls urls, AssetBundleKind kind, string domain, string name)
    {
        var (address, path) = kind switch
        {
            AssetBundleKind.Badge => (urls.BadgeFile, name),
            AssetBundleKind.CatalogIcon or AssetBundleKind.CatalogImage => (urls.CatalogFile, name),
            AssetBundleKind.LibraryImage
                when name.StartsWith(ImageLibraryPaths.HABBICONS, StringComparison.Ordinal) => (
                urls.HabbiconFile,
                name[ImageLibraryPaths.HABBICONS.Length..]
            ),
            AssetBundleKind.LibraryImage => (urls.LibraryFile, name),
            AssetBundleKind.Sound => (urls.SoundFile, name),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

        return address
            .Replace("{domain}", domain, StringComparison.Ordinal)
            .Replace("{name}", PathOf(path), StringComparison.Ordinal);
    }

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

    /// <summary>A file's name in an address; an image library's picture is named with its folders.</summary>
    private static string PathOf(string name) =>
        string.Join('/', name.Split('/').Select(Uri.EscapeDataString));

    public static string Gordon(HabboUrls urls, string domain, string revision, string name) =>
        urls
            .GordonFile.Replace("{domain}", domain, StringComparison.Ordinal)
            .Replace("{revision}", revision, StringComparison.Ordinal)
            .Replace("{name}", Uri.EscapeDataString(name), StringComparison.Ordinal);
}
