using System;
using System.Linq;
using System.Text.RegularExpressions;
using Turbo.Habbo;
using Turbo.Primitives.Gamedata;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// The full addresses of Habbo's image library in a text, in any of its countries and with any
/// scheme: Habbo writes its reception's backgrounds as
/// <c>https://images.habbo.com/c_images/reception/...</c> and its bonus rare's picture as
/// <c>//images.habbo.com/c_images/...</c>. Written as the client's own library's,
/// <c>${image.library.url}reception/...</c>, a picture loads from wherever the hotel's library is:
/// its own copy once that is the hotel's, and Habbo's while it is Habbo's.
/// </summary>
internal sealed class HabboLibraryAddresses
{
    private const string LIBRARY = "${" + ClientImageVariables.IMAGE_LIBRARY + "}";

    /// <summary>A country's hotel: <c>com</c>, <c>de</c>, <c>com.br</c>.</summary>
    private const string DOMAIN = @"[a-z]{2,3}(?:\.[a-z]{2})?";

    /// <summary>A picture's path, up to where a value, an attribute or a JSON string around it ends.</summary>
    private const string PATH = @"(?<path>[^""'\s,;<>\\?#]*)";

    private readonly Regex _address;

    /// <param name="urls">Where this hotel takes Habbo's files from; Habbo's own library is always known.</param>
    public HabboLibraryAddresses(HabboUrls urls)
    {
        var roots = new[] { urls.LibraryFile, HabboUrls.LIBRARY_FILE }
            .Select(RootOf)
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal);

        _address = new Regex(
            $"(?:https?:)?//(?:{string.Join('|', roots)}){PATH}",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
        );
    }

    /// <summary>The text with every such address written as the client's own library's.</summary>
    public string OntoLibrary(string text) => OntoLibrary(text, static _ => true);

    /// <summary>The text with those of them whose picture <paramref name="has"/> written so, by its path under the library.</summary>
    public string OntoLibrary(string text, Func<string, bool> has) =>
        _address.Replace(text, x =>
            has(x.Groups["path"].Value) ? LIBRARY + x.Groups["path"].Value : x.Value
        );

    /// <summary>Whether the text names a picture at Habbo; a folder alone is none.</summary>
    public bool NamesPicture(string text) =>
        _address.Matches(text).Any(x => IsPicture(x.Groups["path"].Value));

    private static bool IsPicture(string path) =>
        path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase);

    /// <summary>The library's host and folder as a pattern: an address with its scheme and <c>{name}</c> taken off.</summary>
    private static string RootOf(string address)
    {
        var scheme = address.IndexOf("//", StringComparison.Ordinal);
        var name = address.IndexOf("{name}", StringComparison.Ordinal);

        return scheme < 0 || name < scheme
            ? ""
            : Regex
                .Escape(address[(scheme + 2)..name])
                .Replace(Regex.Escape("{domain}"), DOMAIN, StringComparison.Ordinal);
    }
}
