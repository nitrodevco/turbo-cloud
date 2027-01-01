using Turbo.Habbo;

namespace Turbo.Gamedata.Configuration;

/// <summary>Habbo's addresses as the hotel's settings have them.</summary>
internal static class HabboUrlsExtensions
{
    /// <summary>Where the gamedata and the furniture's files are.</summary>
    public static HabboUrls Urls(this GamedataConfig config) =>
        new() { Gamedata = config.HabboGamedataUrl, FurnitureFile = config.FurnitureFileUrl };

    /// <summary>Where the client's libraries and the pictures and sounds are.</summary>
    public static HabboUrls Urls(this AssetBundleConfig config) =>
        new()
        {
            GordonFile = config.GordonFileUrl,
            BadgeFile = config.BadgeFileUrl,
            CatalogFile = config.CatalogFileUrl,
            LibraryFile = config.LibraryFileUrl,
            HabbiconFile = config.HabbiconFileUrl,
            SoundFile = config.SoundFileUrl,
            FurnitureIcon = config.FurnitureIconUrl,
        };
}
