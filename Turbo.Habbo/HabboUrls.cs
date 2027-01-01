namespace Turbo.Habbo;

/// <summary>
/// Where Habbo serves its files, as addresses whose <c>{domain}</c>, <c>{revision}</c>,
/// <c>{file}</c> and <c>{name}</c> are filled in (<see cref="Libraries.HabboAssetUrls"/>). These are
/// Habbo's own; a program that lets them be set starts from the same ones.
/// </summary>
public sealed record HabboUrls
{
    public const string GAMEDATA = "https://www.habbo.{domain}/gamedata/{file}/0";
    public const string FURNITURE_FILE =
        "https://images.habbo.{domain}/dcr/hof_furni/{revision}/{name}.swf";
    public const string FURNITURE_ICON =
        "https://images.habbo.{domain}/dcr/hof_furni/{revision}/{name}_icon.png";
    public const string GORDON_FILE =
        "https://images.habbo.{domain}/gordon/flash-assets-{revision}/{name}";
    public const string BADGE_FILE = "https://images.habbo.{domain}/c_images/album1584/{name}";
    public const string CATALOG_FILE = "https://images.habbo.{domain}/c_images/catalogue/{name}";
    public const string LIBRARY_FILE = "https://images.habbo.{domain}/c_images/{name}";
    public const string HABBICON_FILE = "https://images.habbo.{domain}/habbicons/{name}";
    public const string SOUND_FILE = "https://images.habbo.{domain}/dcr/hof_furni/mp3/{name}";

    public static readonly HabboUrls DEFAULT = new();

    /// <summary>A gamedata file; it redirects to the file's current hash.</summary>
    public string Gamedata { get; init; } = GAMEDATA;

    /// <summary>A furniture's library.</summary>
    public string FurnitureFile { get; init; } = FURNITURE_FILE;

    /// <summary>A furniture's icon, by its classname with <c>*</c> as <c>_</c>.</summary>
    public string FurnitureIcon { get; init; } = FURNITURE_ICON;

    /// <summary>A file of the client revision's folder: an effect's, a pet's or a clothing library, a map.</summary>
    public string GordonFile { get; init; } = GORDON_FILE;

    /// <summary>A badge's picture.</summary>
    public string BadgeFile { get; init; } = BADGE_FILE;

    /// <summary>A picture of the catalog: its tree's icons, its pages' headers and teasers.</summary>
    public string CatalogFile { get; init; } = CATALOG_FILE;

    /// <summary>A picture of the client's image library, by its path under it.</summary>
    public string LibraryFile { get; init; } = LIBRARY_FILE;

    /// <summary>A file of the Habbicons' sheets, by its path under their folder: its release, then its name.</summary>
    public string HabbiconFile { get; init; } = HABBICON_FILE;

    /// <summary>A trax sample.</summary>
    public string SoundFile { get; init; } = SOUND_FILE;
}
