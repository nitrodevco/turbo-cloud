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
}
