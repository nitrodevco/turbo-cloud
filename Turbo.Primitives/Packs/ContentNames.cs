using System.Globalization;

namespace Turbo.Primitives.Packs;

/// <summary>
/// How a section names what an item lacks (<see cref="IContentSection.MissingAsync"/>) where
/// what arrives later is matched to it (<see cref="IPackRetry"/>): both sides spell the
/// name here, so an item that waits for a furni is found when that furni is made. A section
/// whose rows another's items wait for names them the same way (<see cref="IContentSection.Brings"/>).
/// </summary>
public static class ContentNames
{
    /// <summary>
    /// What a part of Habbo's that the hotel has not comes with: one name for all of them, as
    /// Habbo's figure data is taken in whole.
    /// </summary>
    public const string HABBO_CLOTHING = "Habbo's newer clothing";

    /// <summary>A furni, by its classname.</summary>
    public static string Furni(string className) => $"furni {className}";

    /// <summary>A currency, by what it is (<c>CurrencyKeys.KeyOf</c>: <c>activity_points:5</c>).</summary>
    public static string Currency(string key) => $"currency {key}";

    /// <summary>A catalog page, by its internal name.</summary>
    public static string CatalogPage(string name) => $"catalog page {name}";

    /// <summary>A badge's picture, by the badge's code.</summary>
    public static string BadgePicture(string code) => $"badge picture {code}";

    /// <summary>A piece of clothing of the hotel's own, by what packs call it (<c>figure_sets.name</c>).</summary>
    public static string ClothingPiece(string name) => $"clothing piece {name}";

    /// <summary>A part one of the hotel's own clothing bundles draws, by its type and the number the bundle's file has for it.</summary>
    public static string ClothingPart(string bundle, string type, int number) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"clothing part {type} {number} of {bundle.ToLowerInvariant()}"
        );

    /// <summary>An avatar effect of the hotel's own, by its bundle.</summary>
    public static string Effect(string bundle) => $"effect {bundle.ToLowerInvariant()}";

    /// <summary>A pet of the hotel's own, by its bundle.</summary>
    public static string Pet(string bundle) => $"pet {bundle.ToLowerInvariant()}";

    /// <summary>An asset bundle, by its key in a pack (<see cref="PackBundles.KeyOf"/>).</summary>
    public static string Bundle(string key) => $"asset bundle {key}";

    /// <summary>A chat style, by the id the client knows its bubble by.</summary>
    public static string ChatStyle(string id) => $"chat style {id}";

    /// <summary>A picture of the image library, by its path there.</summary>
    public static string Picture(string path) => $"picture {path}";

    /// <summary>One of the external texts, by its key.</summary>
    public static string Text(string key) => $"text {key}";
}
