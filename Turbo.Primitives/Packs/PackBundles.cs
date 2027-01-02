namespace Turbo.Primitives.Packs;

/// <summary>
/// How a pack names its asset bundles (<c>content/bundles/</c>): each by the folder of its kind
/// and its own name. A section whose items are of one bundle names it so, to see whether the
/// hotel has the pack's (<see cref="ContentBatch.IsHotelsOwn"/>).
/// </summary>
public static class PackBundles
{
    /// <summary>The section that brings them.</summary>
    public const string SECTION = "bundles";

    public const string CLOTHING = "clothing";
    public const string EFFECTS = "effects";
    public const string FURNITURE = "furniture";
    public const string PETS = "pets";

    /// <summary>What separates the folder from the name.</summary>
    public const char MARK = '/';

    public static string KeyOf(string folder, string name) => $"{folder}{MARK}{name}";
}
