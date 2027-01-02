namespace Turbo.Primitives.Gamedata;

/// <summary>
/// The client's external variables that say where it loads the bundles of what players see from,
/// each an address with the library's name in the place of <c>%libname%</c> (nitro-renderer
/// <c>RoomContentLoader</c>, <c>AvatarRenderManager</c>). A publish adds the ones a hotel has none of
/// (<c>docs/asset-bundles.md</c>, <i>Where players load them from</i>).
/// </summary>
public static class ClientBundleVariables
{
    /// <summary>A clothing library, by the figure map's <c>lib</c>.</summary>
    public const string AVATAR = "asset.bundles.avatar";

    /// <summary>An avatar effect's library, by the effect map's <c>lib</c>.</summary>
    public const string EFFECTS = "asset.bundles.effects";

    /// <summary>A furniture's library, by its classname without the colour.</summary>
    public const string FURNITURE = "asset.bundles.furni";

    /// <summary>A pet type's library, by its name in <c>renderer.petTypes</c>.</summary>
    public const string PETS = "asset.bundles.pets";

    /// <summary>A library of the client's own (its windows' templates, the avatar data), by its name. No publish adds it.</summary>
    public const string TEMPLATES = "asset.bundles.templates";
}
