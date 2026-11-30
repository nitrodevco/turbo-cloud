using System;

namespace Turbo.Primitives.ClientModules;

/// <summary>
/// Where the gamedata host serves what a plugin gives clients (<c>docs/client-modules.md</c>), each
/// under <c>/gamedata/plugins/&lt;key&gt;/</c>: <c>assets/&lt;path&gt;</c>, a file of its <c>wwwroot/</c>
/// or its built client module, and <c>patches/&lt;hash&gt;</c>, its window patches.
/// </summary>
public static class PluginFileAddresses
{
    /// <summary>Where every plugin's address starts, before <c>&lt;plugin key&gt;/</c>.</summary>
    public const string ROUTE = "/gamedata/plugins/";

    /// <summary>The folder of a plugin's address its files are under.</summary>
    public const string ASSETS = "assets";

    /// <summary>The folder of a plugin's address its window patches are under, before their hash.</summary>
    public const string PATCHES = "patches";

    /// <summary>
    /// What a served patch file names as its <c>base</c>, read against its own address
    /// (<c>patches/&lt;hash&gt;</c>): the plugin's files, where a relative asset its ops bind is
    /// (nitro-next <c>docs/template-patches.md</c>).
    /// </summary>
    public const string PATCH_FILE_BASE = "../" + ASSETS + "/";

    /// <summary>Where the plugin <paramref name="key"/>'s address starts, site-relative, ending in <c>/</c>.</summary>
    public static string RootOf(string key) => $"{ROUTE}{Uri.EscapeDataString(key)}/";

    /// <summary>
    /// Where the plugin <paramref name="key"/>'s files are, site-relative, ending in <c>/</c>: what a
    /// path in its <c>wwwroot/</c> is read against.
    /// </summary>
    public static string FilesOf(string key) => $"{RootOf(key)}{ASSETS}/";

    /// <summary>
    /// The path in the plugin <paramref name="key"/>'s <c>wwwroot/</c> that an address of one of its
    /// files names (<c>.../gamedata/plugins/night/assets/styles/a.png?v=...</c>), unescaped; null for
    /// an address that names no file of the plugin's.
    /// </summary>
    public static string? PathOf(string key, string address)
    {
        var files = FilesOf(key);
        var at = address.IndexOf(files, StringComparison.Ordinal);

        if (at < 0)
            return null;

        var path = address[(at + files.Length)..].Split('?', '#')[0];

        return path.Length == 0 ? null : Uri.UnescapeDataString(path);
    }
}
