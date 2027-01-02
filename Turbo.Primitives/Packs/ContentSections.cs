namespace Turbo.Primitives.Packs;

/// <summary>
/// The sections whose rows another section's rows name (<see cref="ContentUse"/>), by the name
/// each has in a pack (<see cref="IContentSection.Name"/>). Asset bundles are
/// <see cref="PackBundles.SECTION"/> and furniture <see cref="PackFurniture.SECTION"/>.
/// </summary>
public static class ContentSections
{
    public const string CATALOG_PAGES = "catalog-pages";
    public const string CHAT_STYLES = "chat-styles";
    public const string CLOTHING = "clothing";
    public const string CURRENCIES = "currencies";
    public const string EFFECTS = "effects";
    public const string FURNITURE_BEHAVIOURS = "furniture-behaviours";
    public const string IMAGES = "c_images";
    public const string PETS = "pets";
    public const string TEXTS = "texts";
}
