namespace Turbo.Primitives.Packs;

/// <summary>
/// How a section names what an item lacks (<see cref="IContentSection.MissingAsync"/>) where
/// what arrives later is matched to it (<see cref="IPackRetry"/>): both sides spell the
/// name here, so an item that waits for a furni is found when that furni is made. A section
/// whose rows another's items wait for names them the same way (<see cref="IContentSection.Brings"/>).
/// </summary>
public static class ContentNames
{
    /// <summary>A furni, by its classname.</summary>
    public static string Furni(string className) => $"furni {className}";

    /// <summary>A currency, by what it is (<c>CurrencyKeys.KeyOf</c>: <c>activity_points:5</c>).</summary>
    public static string Currency(string key) => $"currency {key}";

    /// <summary>A catalog page, by its internal name.</summary>
    public static string CatalogPage(string name) => $"catalog page {name}";

    /// <summary>A badge's picture, by the badge's code.</summary>
    public static string BadgePicture(string code) => $"badge picture {code}";

    /// <summary>One of the external texts, by its key.</summary>
    public static string Text(string key) => $"text {key}";
}
