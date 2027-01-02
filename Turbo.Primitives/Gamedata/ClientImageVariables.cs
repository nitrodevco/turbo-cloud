namespace Turbo.Primitives.Gamedata;

/// <summary>
/// The client's external variables that say where it loads its pictures from, each an address the
/// client puts a picture's name into (nitro-react <c>CatalogView</c>, <c>configValues</c>,
/// nitro-renderer <c>RoomContentLoader</c>). A publish points them at its target once the target
/// holds the pictures (<c>docs/asset-bundles.md</c>, <i>Where players load them from</i>).
/// </summary>
public static class ClientImageVariables
{
    /// <summary>A catalog page's icon, <c>%name%</c> its number.</summary>
    public const string CATALOG_ICON = "catalog.icons.url";

    /// <summary>A catalog page's header or teaser, <c>%name%</c> its <c>image_data</c> name.</summary>
    public const string CATALOG_IMAGE = "asset.urls.catalog";

    /// <summary>A furniture's icon, <c>%libname%</c> its bundle and <c>%param%</c> its colour (<c>_N</c>).</summary>
    public const string FURNI_ICON = "asset.urls.icons.furni";

    /// <summary>A badge, <c>%badgename%</c> its code.</summary>
    public const string BADGE = "badge.asset.url";

    /// <summary>
    /// Habbo's image library (<c>c_images/</c>), the folder the client puts a picture's path under:
    /// the reception's, room models', notifications' and many more.
    /// </summary>
    public const string IMAGE_LIBRARY = "image.library.url";

    /// <summary>
    /// The library's <c>catalogue/</c>. This and the library's other folders' variables hold a full
    /// address: the client fills in one <c>${...}</c> and not one in what that was.
    /// </summary>
    public const string CATALOGUE = "image.library.catalogue.url";

    /// <summary>The library's <c>Quests/</c>: the quests', their campaigns' and the achievement categories'.</summary>
    public const string QUESTS = "image.library.questing.url";

    /// <summary>The library's <c>dailytasks/</c>.</summary>
    public const string DAILY_TASKS = "image.library.dailytasks.url";

    /// <summary>The library's <c>Badgeparts/</c>, which the group badge editor draws from.</summary>
    public const string BADGE_PARTS = "image.library.badgepart.url";

    /// <summary>
    /// The folder of the pictures of wallpapers, floors and landscapes for sale
    /// (<see cref="Catalog.WallProductPictures"/>), without the <c>/</c> the client puts after it.
    /// </summary>
    public const string CATALOG_PRODUCT = "catalog.asset.url";

    /// <summary>The Habbicons' folder, which the client puts their release after.</summary>
    public const string HABBICONS = "habbicons.url";
}
