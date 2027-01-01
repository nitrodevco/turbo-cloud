using System;

namespace Turbo.Primitives.Gamedata;

/// <summary>
/// A file's address as the client asks for it where it allows nothing but https, as for the
/// pictures of room branding furni (habbo-js <c>FurnitureRoomBrandingLogic</c> turns <c>http:</c>
/// into <c>https:</c>).
/// </summary>
public static class HttpsAddress
{
    private const string HTTPS = "https:";

    /// <summary>
    /// The address over https, for one written <c>https://</c>, <c>http://</c> or <c>//</c>; null
    /// for anything else, which no other server can be asked for.
    /// </summary>
    public static string? Of(string? address)
    {
        var text = address?.Trim() ?? string.Empty;

        if (text.StartsWith("//", StringComparison.Ordinal))
            text = HTTPS + text;
        else if (text.StartsWith("http:", StringComparison.OrdinalIgnoreCase))
            text = HTTPS + text["http:".Length..];

        return
            Uri.TryCreate(text, UriKind.Absolute, out var url)
            && url.Scheme == Uri.UriSchemeHttps
            && url.Host.Length > 0
            ? text
            : null;
    }
}
