using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Primitives.Gamedata;

/// <summary>
/// The client's image library (<c>c_images/</c>) as the hotel keeps it: its folders, and which
/// kind keeps a file of it. The catalog's icons and pictures and the badges are in the library's own
/// <see cref="CATALOGUE"/> and <see cref="BADGES"/>, as Habbo has them, and are kinds of their own
/// (<see cref="KINDS"/>); so that a file has one record, every path under the library belongs to one
/// of them (<see cref="OwnerOf"/>).
/// </summary>
public static partial class ImageLibraryPaths
{
    /// <summary>The library's own folder in the asset folder, and on an asset host.</summary>
    public const string ROOT = "c_images/";

    /// <summary>The catalog's: its tree's icons, its pages' headers and teasers, its front page's promos, its wall products'.</summary>
    public const string CATALOGUE = "catalogue/";

    /// <summary>The badges', and pictures of notices and promos beside them.</summary>
    public const string BADGES = "album1584/";

    /// <summary>The quests', their campaigns' and the achievement categories'.</summary>
    public const string QUESTS = "Quests/";

    /// <summary>The daily tasks'.</summary>
    public const string DAILY_TASKS = "dailytasks/";

    /// <summary>The parts of group badges.</summary>
    public const string BADGE_PARTS = "Badgeparts/";

    /// <summary>The Habbicons' sheets, which Habbo keeps beside its library and a hotel in it.</summary>
    public const string HABBICONS = "habbicons/";

    /// <summary>The kinds whose files are in the library.</summary>
    public static readonly IReadOnlyList<AssetBundleKind> KINDS =
    [
        AssetBundleKind.LibraryImage,
        AssetBundleKind.CatalogImage,
        AssetBundleKind.CatalogIcon,
        AssetBundleKind.Badge,
    ];

    /// <summary>
    /// The kind that keeps the file at <paramref name="path"/> under the library, and its name
    /// there: <c>catalogue/icon_80.png</c> is the catalog icon <c>icon_80.png</c>,
    /// <c>catalogue/spring.png</c> the catalog picture <c>spring.png</c>, <c>album1584/ADM.gif</c>
    /// the badge <c>ADM.gif</c>, and any other path - a PNG beside the badges, which a notice shows,
    /// and one in a folder under these too - the library picture of that path.
    /// </summary>
    public static (AssetBundleKind Kind, string Name) OwnerOf(string path) =>
        FileIn(CATALOGUE, path) is { } picture
            ? (
                IsCatalogIcon(picture) ? AssetBundleKind.CatalogIcon : AssetBundleKind.CatalogImage,
                picture
            )
        : FileIn(BADGES, path) is { } badge && IsBadge(badge) ? (AssetBundleKind.Badge, badge)
        : (AssetBundleKind.LibraryImage, path);

    /// <summary>Whether a file of <see cref="BADGES"/> is a badge, which the client asks for as <c>&lt;code&gt;.gif</c>.</summary>
    public static bool IsBadge(string name) =>
        name.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a file of <see cref="CATALOGUE"/> is an icon of the catalog's tree, <c>icon_&lt;n&gt;.png</c>.</summary>
    public static bool IsCatalogIcon(string name) => CatalogIcon().IsMatch(name);

    /// <summary>The name of a file directly in a folder; null for any other path.</summary>
    private static string? FileIn(string folder, string path) =>
        path.StartsWith(folder, StringComparison.Ordinal)
        && path.Length > folder.Length
        && !path.AsSpan(folder.Length).Contains('/')
            ? path[folder.Length..]
            : null;

    [GeneratedRegex(@"^icon_[0-9]+\.png$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CatalogIcon();
}
