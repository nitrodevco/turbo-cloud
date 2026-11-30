using System;

namespace Turbo.Primitives.ClientModules;

/// <summary>
/// Where the gamedata host serves what a plugin gives clients (<c>docs/client-modules.md</c> §3),
/// under <c>/gamedata/plugins/&lt;key&gt;/</c>:
/// <list type="bullet">
/// <item><c>&lt;path&gt;</c>, the file <c>wwwroot/src/&lt;path&gt;</c> of its folder, or its built client
/// module by its name. Nothing else of its folder is served: a file of <c>wwwroot/</c> outside
/// <see cref="SOURCE"/>, or anywhere else, is the hotel's to read, not the client's.</item>
/// <item><c>patches/&lt;hash&gt;</c>, its window patches: its <c>wwwroot/template-patches.json</c>,
/// beside <see cref="SOURCE"/> rather than in it.</item>
/// </list>
/// </summary>
public static class PluginFileAddresses
{
    /// <summary>Where every plugin's address starts, before <c>&lt;plugin key&gt;/</c>.</summary>
    public const string ROUTE = "/gamedata/plugins/";

    /// <summary>
    /// The folder of a plugin's <c>wwwroot/</c> that clients are served: <c>wwwroot/src/&lt;path&gt;</c>
    /// is at <c>/gamedata/plugins/&lt;key&gt;/&lt;path&gt;</c>.
    /// </summary>
    public const string SOURCE = "src";

    /// <summary>The folder of a plugin's address its window patches are at, before their hash.</summary>
    public const string PATCHES = "patches";

    /// <summary>
    /// What a served patch file names as its <c>base</c>, read against its own address
    /// (<c>patches/&lt;hash&gt;</c>): the plugin's files (<see cref="FilesOf"/>), where a relative asset
    /// its ops bind is (nitro-next <c>docs/template-patches.md</c>).
    /// </summary>
    public const string PATCH_FILE_BASE = "../";

    /// <summary>
    /// Where the plugin <paramref name="key"/>'s files are, site-relative, ending in <c>/</c>: what a
    /// path in its <c>wwwroot/src/</c> is read against.
    /// </summary>
    public static string FilesOf(string key) => $"{ROUTE}{Uri.EscapeDataString(key)}/";

    /// <summary>
    /// The path in the plugin <paramref name="key"/>'s <c>wwwroot/src/</c> that an address of one of
    /// its files names (<c>.../gamedata/plugins/night/styles/a.png?v=...</c>), unescaped; null for an
    /// address that names no file of the plugin's.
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
